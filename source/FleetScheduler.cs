using System.IO;
namespace RelayDesk;

internal partial class Desk {
    static bool FleetHost(Profile host) {
        try{WorkerIdentity(host);return true;}
        catch(InvalidOperationException){return false;}
    }
    static bool FleetAvailable(WorkState job,TeamSpace local) =>
        job.Owner==null && job.Result=="" && job.Request.Earliest<=DateTimeOffset.UtcNow &&
        !local.Claims.ContainsKey(job.Request.Id) && !local.WorkerDrafts.ContainsKey(job.Request.Id);

    // A PC with a fast model returns to the queue sooner. Each slot reserves only its next request.
    // The team room's create-once claim file arbitrates with PCs using the same shared filesystem.
    static async Task<(int Saved,int Skipped)> RunFleet(
        TeamRoom room,TeamSpace local,string author,IReadOnlyList<WorkState> reviewed,
        IReadOnlyList<Profile> hosts,int parallel,Func<bool> live,Action persist,
        Func<WorkState,Profile,CancellationToken,Task<string>> reply,
        Action<WorkState,string> progress,CancellationToken cancellation) {
        if(!ExchangePack.Clean(author,48,false)||reviewed.Count is <1 or >12||
           reviewed.Select(w=>w.Request.Id).Distinct().Count()!=reviewed.Count||
           reviewed.Any(w=>!FleetAvailable(w,local)))
            throw new InvalidOperationException("Select 1 to 12 distinct, ready requests without existing local claims or drafts.");
        if(hosts.Count==0||hosts.Any(h=>!FleetHost(h))||hosts.Select(h=>h.Id).Distinct().Count()!=hosts.Count||
           parallel is <1 or >4||parallel>hosts.Count)
            throw new InvalidOperationException("Choose local profiles and at most one slot per profile, up to four at a time.");
        using var batch=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var token=batch.Token;
        var queue=new Queue<WorkState>(reviewed);
        var available=new Queue<Profile>(hosts);
        object gate=new();
        int completed=0,skipped=0;
        void Continue(){
            token.ThrowIfCancellationRequested();
            if(!live()){batch.Cancel();throw new OperationCanceledException(token);}
        }
        async Task Slot(){
            try{
                while(true){
                    Continue();
                    WorkState item;
                    Profile host;
                    lock(gate){
                        if(queue.Count==0)return;
                        item=queue.Dequeue();host=available.Dequeue();
                    }
                    var id=item.Request.Id;
                    try {
                        progress(item,"Claiming  /  "+host.Name);
                        Continue();
                        WorkerClaim claim;
                        try{
                            claim=await Task.Run(()=>{
                                token.ThrowIfCancellationRequested();
                                return room.Claim(item,author);
                            },token);
                        }catch(Exception ex)when(ex is IOException or InvalidOperationException){
                            // Distinguish an actual competing claim or newer attempt from an unavailable share.
                            if(await Task.Run(()=>room.CurrentWork(id),token)==item)throw;
                            Interlocked.Increment(ref skipped);progress(item,"Changed or claimed elsewhere");continue;
                        }
                        // A successful reservation must survive a stop that arrived during the file operation.
                        lock(gate){
                            local.Claims.Add(id,claim.Id);
                            persist();
                        }
                        Continue();
                        var reserved=item with {Owner=claim};
                        if(await Task.Run(()=>room.CurrentWork(id),token)!=reserved)
                            throw new InvalidOperationException("The claim changed before inference. Review it in Workers.");
                        Continue();
                        progress(item,"Running  /  "+host.Name);
                        string text=await reply(reserved,host,token);
                        Continue();
                        if(!ExchangePack.Clean(text,96000,true))
                            throw new InvalidOperationException("The response was empty or exceeded the worker draft limit.");
                        if(await Task.Run(()=>room.CurrentWork(id),token)!=reserved)
                            throw new InvalidOperationException("The request changed. Check the queue in Workers.");
                        Continue();
                        lock(gate){
                            if(local.Claims.GetValueOrDefault(id)!=claim.Id||!local.WorkerDrafts.TryAdd(id,text))
                                throw new InvalidOperationException("A local claim or draft changed. Review it in Workers.");
                            persist();completed++;
                        }
                        progress(item,"Private draft  /  "+host.Name);
                    }finally{lock(gate)available.Enqueue(host);}
                }
            }catch{batch.Cancel();throw;}
        }
        await Task.WhenAll(Enumerable.Range(0,Math.Min(parallel,reviewed.Count)).Select(_=>Slot()));
        return (completed,skipped);
    }
}
