using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{
    foreach(var dir in args[..2]){
        string path=Path.Combine(dir,n.Name+".dll");
        if(File.Exists(path))return ctx.LoadFromAssemblyPath(path);
    }
    return null;
};
var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(args[0],"XivCircleStudio.dll"));
var core=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(args[0],"MediaPlayerCore.dll"));
var mgr=core.GetType("MediaPlayerCore.YtDlp.YtDlpManager");
using var manager=(IDisposable)Activator.CreateInstance(mgr,args[2],720);
var type=asm.GetType("XivCircle.Video");
using var worker=(IDisposable)Activator.CreateInstance(type,args[0],args[3],args[4],0,manager,720);
string stage="";
for(int i=0;i<950;i++){
 string current=(string)type.GetField("Stage").GetValue(worker);
 if(current!=stage)Console.WriteLine(stage=current);
 string error=(string)type.GetField("Error").GetValue(worker);
 if(error!="")throw new Exception(error);
 if((bool)type.GetField("Ready").GetValue(worker)){
    Console.WriteLine("PASS plugin -> YtDlpManager -> worker -> first decoded frame");
    return;
 }
 await Task.Delay(100);
}
throw new Exception("Timed out");
