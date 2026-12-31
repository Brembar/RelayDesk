using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static RelayDesk.View;

namespace RelayDesk;

// Use System32 only. A missing NVIDIA driver doesn't block CPU and RAM monitoring.
internal static class MachineStats {
    [StructLayout(LayoutKind.Sequential)]
    private struct Ram {
        public uint Size, Load;
        public ulong Total, Available, Page, FreePage, Virtual, FreeVirtual, Extended;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct GpuMemory { public ulong Total, Free, Used; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GpuLoad { public uint Gpu, Memory; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Ram stats);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
    [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
    [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr handle);
    [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetName(IntPtr device,[Out] byte[] name,uint size);
    [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out GpuLoad load);
    [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out GpuMemory memory);
    public record Gauge(string Name, string Value, double? Load, string Colour);
    public static List<Gauge> Read(){
        var result=new List<Gauge>();
        var ram=new Ram{Size=(uint)Marshal.SizeOf<Ram>()};
        bool sampled=GetSystemTimes(out ulong i,out ulong k,out ulong u);
        Thread.Sleep(240);
        if(sampled&&GetSystemTimes(out var i2,out var k2,out var u2)&&k2+u2>k+u){
            var usage=Math.Clamp(1-(double)(i2-i)/(k2+u2-k-u),0,1);
            result.Add(new("Processor",$"{usage:P0}  ·  {Environment.ProcessorCount} threads",usage,Mint));
        }
        if(GlobalMemoryStatusEx(ref ram)&&ram.Total>0)
            result.Add(MemoryGauge("System RAM",ram.Total-ram.Available,ram.Total));
        int start=result.Count;
        try{
            if(nvmlInit_v2()==0){
                try{
                    if(nvmlDeviceGetCount_v2(out var count)==0)for(uint n=0;n<count;n++){
                        if(nvmlDeviceGetHandleByIndex_v2(n,out var device)!=0)continue;
                        byte[] raw=new byte[128];
                        var name=nvmlDeviceGetName(device,raw,(uint)raw.Length)==0?
                            System.Text.Encoding.ASCII.GetString(raw).TrimEnd('\0'):"GPU "+n;
                        if(nvmlDeviceGetUtilizationRates(device,out var load)==0)
                            result.Add(new(name,load.Gpu+"%",Math.Clamp(load.Gpu/100d,0,1),Mint));
                        if(nvmlDeviceGetMemoryInfo(device,out var mem)==0&&mem.Total>0)
                            result.Add(MemoryGauge("VRAM  ·  GPU "+n,mem.Used,mem.Total));
                    }
                }finally{nvmlShutdown();}
            }
        }catch(Exception ex)when(ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException){}
        if(start==result.Count)result.Add(new("NVIDIA GPU","No driver counters available",null,Dim));
        return result;
    }
    private static Gauge MemoryGauge(string title,ulong used,ulong total)=>
        new(title,$"{used/1073741824d:N1} / {total/1073741824d:N1} GiB",Math.Clamp((double)used/total,0,1),Blue);
}
internal partial class Desk {
    private FrameworkElement HardwareGauges(){
        var gauges=Stack(T("Reading processor and memory counters…",13,Soft));
        var last=View.Clip("Live",12,Mint);
        var container=Box(Stack(Dock(T("System load",15,Ink,true),right:last).M(0,0,0,14),gauges),"102022",16,12,Line);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        bool pending=false;
        async void MeasureHardware(){
            if(pending||!container.IsLoaded)return;
            pending=true;
            try{
                var snapshot=await Task.Run(MachineStats.Read);
                if(!container.IsLoaded)return;
                gauges.Children.Clear();
                foreach(var metric in snapshot){
                    gauges.Children.Add(Dock(View.Clip(metric.Name,13,Soft),right:T(metric.Value,13,Ink,true)));
                    if(metric.Load is double v){
                        var row=new Grid{Height=5};
                        row.ColumnDefinitions.Add(new(){Width=new(v,GridUnitType.Star)});
                        row.ColumnDefinitions.Add(new(){Width=new(1-v,GridUnitType.Star)});
                        row.Children.Add(Box(null,v>.9?Gold:metric.Colour,0,2));
                        gauges.Children.Add(Box(row,"233B3B",0,3).M(0,6,0,10));
                    }
                }
                last.Text="Live  ·  "+DateTime.Now.ToString("HH:mm:ss");
            }catch(Exception){last.Text="Unavailable";}finally{pending=false;}
        }
        timer.Tick+=(_,_)=>MeasureHardware();
        container.Loaded+=(_,_)=>{MeasureHardware();if(!App.Testing)timer.Start();};
        container.Unloaded+=(_,_)=>timer.Stop();
        return container;
    }
}
