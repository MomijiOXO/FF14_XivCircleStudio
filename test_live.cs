// Run against an actively broadcasting room. No playback state is sent to the sync server.
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{
    foreach(var dir in args[..2]){
        var path=Path.Combine(dir,n.Name+".dll");
        if(File.Exists(path))return ctx.LoadFromAssemblyPath(path);
    }
    return null;
};
var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(args[0],"XivCircleStudio.dll"));
var core=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(args[0],"MediaPlayerCore.dll"));
using var manager=(IDisposable)Activator.CreateInstance(core.GetType("MediaPlayerCore.YtDlp.YtDlpManager"),args[2],720);
var type=asm.GetType("XivCircle.Video");
var detect=type.GetMethod("BiliRoom",BindingFlags.Static|BindingFlags.NonPublic);
if(detect!=null){
    bool Room(string url)=>(bool)detect.Invoke(null,new object[]{new Uri(url)});
    if(!Room("https://live.bilibili.com/14047?hotRank=0&trackid=test")||
       Room("https://www.bilibili.com/video/BV1234567890")||Room("https://live.bilibili.com/record/14047"))throw new Exception("Room classification");
    Console.WriteLine("PASS room, tracking query, replay and VOD detection");
}
using var worker=(IDisposable)Activator.CreateInstance(type,args[0],args[3],args[4],0,manager,720);
var view=(MemoryMappedViewAccessor)type.GetField("view",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(worker);
object Field(string name)=>type.GetField(name)?.GetValue(worker);
void Command(string cmd)=>type.GetMethod("Send").Invoke(worker,new object[]{cmd});
long start=0;
int last=0;
string stage="";
for(int i=0;i<1200;i++){
    await Task.Delay(100);
    if((string)Field("Stage")!=stage)Console.WriteLine(stage=(string)Field("Stage"));
    if((string)Field("Error")!="")throw new Exception((string)Field("Error"));
    if((bool)Field("End"))throw new Exception("Unexpected end");
    if(!(bool)Field("Ready"))continue;
    if(start==0){
        Console.WriteLine($"ready live={Field("Live")} duration={Field("Length")}");
        await Task.Delay(2200);
        Command("play");start=Environment.TickCount64;
    }
    if(i%40==0){
        int counter=view.ReadInt32(0);
        Console.WriteLine($"elapsed={Environment.TickCount64-start} frames={counter/2} duration={Field("Length")} time={Field("Time")}");
        if(counter==last)throw new Exception("Frame counter stalled");
        last=counter;
    }
    if(detect!=null&&(!(bool)Field("Live")||(long)Field("Length")!=0))throw new Exception("Unexpected duration");
    if(Environment.TickCount64-start>=30000){Console.WriteLine("PASS 30s continuous frames");return;}
}
throw new Exception("Timeout");
