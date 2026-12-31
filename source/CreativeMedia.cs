using System.IO;
using System.Text;
using System.Windows.Threading;
using static System.Math;
namespace RelayDesk;

internal static class CreativeMedia {
    public const int Rate=24000, Fps=15;
    public static readonly string[] Scores=["Glass keys","Velvet pads","Pulse"];
    public static readonly string[] Effects=["Shimmer","Flyby","Impact"];
    public static readonly string[] Tracks=["Music + effect","Music","Effect","Silent"];
    public static short[] Samples(CreativeData d,string track){
        int seconds=Clamp(d.Seconds,1,12);
        var samples=new short[seconds*Rate];
        if(track=="Silent")return samples;
        var rng=new Random(d.Seed);
        double beat=60d/Clamp(d.Tempo,55,180),key=110*Pow(2,rng.Next(7)/12d);
        int[] intervals=[0,3,5,7,10,12,15,19];
        int prev=-1;double f=key,noise=0;
        for(int i=0;i<samples.Length;i++){
            double t=i/(double)Rate, b=t/beat, v=0;
            if(track!="Effect"){
                int step=(int)(b*2);
                if(prev!=step){prev=step;f=key*2*Pow(2,intervals[rng.Next(intervals.Length)]/12d);}
                double a=Tau*f*t,u=(b*2-step)*beat*.5;
                double body=.16*Sin(Tau*key*t)+.11*Sin(Tau*key*1.5*t+.25*Sin(t*3));
                double strike=(1-Exp(-u*220))*(1-Exp(-(beat*.5-u)*105));
                v=body*(.78+.2*Sin(b*Pi2))+strike*(d.Score switch{
                    "Velvet pads"=>.18*Sin(a+.31*Sin(t*3))+.115*Sin(a*.5),
                    "Pulse"=>.33*Exp(-7*u)*Tanh(2*Sin(a*.5))+.16*Sin(Tau*53*t)*Exp(-13*u),
                    _=>Exp(-5*u)*(.34*Sin(a)+.085*Sin(2.01*a)+.04*Sin(a*3.98))
                });
            }
            if(track!="Music"){
                noise=.84*noise+.16*(rng.NextDouble()*2-1);
                double u=t-.03;
                if(u>=0)v+=d.Effect switch{
                    "Flyby"=>Exp(-Pow((u-.82)*3.5,2))*(noise+.16*Sin(Tau*key*(3*u-u*u))),
                    "Impact"=>Exp(-u*6)*(.62*Sin(Tau*(52*u+11*(1-Exp(-u*22))))+noise*1.7),
                    _=>.28*Exp(-u*2.5)*(Sin(Tau*key*7*u)+.52*Sin(Tau*key*10.5*u))
                }*Min(1,u*240);
            }
            samples[i]=(short)(27000*Tanh(v)*Min(1,t*40)*Min(1,(seconds-t)*5));
        }
        return samples;
    }
    const double Pi2=2*PI;
    static void Pcm(BinaryWriter w){w.Write(0x00010001);w.Write(Rate);w.Write(Rate*2);w.Write(0x00100002);}
    public static byte[] Wave(short[] samples){
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        w.Write("RIFF"u8);w.Write(36+samples.Length*2);w.Write("WAVEfmt "u8);w.Write(16);Pcm(w);
        w.Write("data"u8);w.Write(samples.Length*2);w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()));
        return stream.ToArray();
    }

    // Interleave one independent JPEG and one block of PCM per frame. Index offsets start at the movi tag.
    public static async Task<byte[]> Video(CreativeData d,CancellationToken ct,Action<int> progress){
        int n=Clamp(d.Seconds,1,12)*Fps,width=d.Width,height=width*9/16,buf=width*height*3;
        bool sound=d.Mix!="Silent";
        var pcm=Wave(Samples(d,d.Mix));
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        void Tag(string tag)=>w.Write(Encoding.ASCII.GetBytes(tag));
        long Start(string tag,string type=""){Tag(tag);long p=stream.Position;w.Write(0);Tag(type);return p;}
        void End(long p){
            var len=(int)(stream.Position-p-4);
            stream.Position=p;w.Write(len);stream.Position+=len;
            if((len&1)!=0)w.Write((byte)0);
        }
        var root=Start("RIFF","AVI ");
        var header=Start("LIST","hdrl");
        var avih=Start("avih");
        w.Write(1000000/Fps);w.Write(buf*Fps+Rate*2);w.Write(0);w.Write(0x110);w.Write(n);w.Write(0);
        w.Write(sound?2:1);w.Write(buf);w.Write(width);w.Write(height);w.Write(new byte[16]);End(avih);
        void StreamHeader(bool audio){
            var strl=Start("LIST","strl");
            var sh=Start("strh");Tag(audio?"auds":"vids");if(audio)w.Write(0);else Tag("MJPG");
            w.Write(new byte[12]);w.Write(audio?2:1);w.Write(audio?Rate*2:Fps);w.Write(0);
            w.Write(audio?n*Rate/Fps:n);w.Write(audio?Rate*2/Fps:buf);w.Write(-1);w.Write(audio?2:0);
            w.Write(0);w.Write((short)(audio?0:width));w.Write((short)(audio?0:height));End(sh);
            var sf=Start("strf");
            if(audio)Pcm(w);
            else {w.Write(40);w.Write(width);w.Write(height);w.Write(0x00180001);Tag("MJPG");w.Write(buf);w.Write(new byte[16]);}
            End(sf);End(strl);
        }
        StreamHeader(false);if(sound)StreamHeader(true);End(header);
        var movi=Start("LIST","movi");
        var entries=new List<(string tag,int offset,int length)>();
        void Block(string tag,byte[] data,int start,int length){
            entries.Add((tag,(int)(stream.Position-movi-4),length));var p=Start(tag);w.Write(data,start,length);End(p);
        }
        for(int i=0;i<n;i++){
            ct.ThrowIfCancellationRequested();
            var jpg=CreativeArt.Encode(CreativeArt.Frame(d,i/(double)n,width),true);
            Block("00dc",jpg,0,jpg.Length);
            if(sound)Block("01wb",pcm,44+i*Rate*2/Fps,Rate*2/Fps);
            progress((i+1)*100/n);
            await Dispatcher.Yield(DispatcherPriority.Background);
        }
        End(movi);
        var idx=Start("idx1");
        foreach(var entry in entries){Tag(entry.tag);w.Write(16);w.Write(entry.offset);w.Write(entry.length);}
        End(idx);End(root);return stream.ToArray();
    }
}
