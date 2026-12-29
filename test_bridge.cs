// Local integration check for compiled HttpClient bridge; uses a synthetic room.
using System;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
class BridgeCheck {
 static async Task Main(string[] args){
  AssemblyLoadContext.Default.Resolving+=(ctx,name)=>{
    var f=Path.Combine(args[1],name.Name+".dll");return File.Exists(f)?ctx.LoadFromAssemblyPath(f):null;};
  var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
  var type=asm.GetType("XivCircle.Controller");
  var obj=RuntimeHelpers.GetUninitializedObject(type);
  const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
  type.GetField("http",flags).SetValue(obj,new HttpClient());
  type.GetField("peer",flags).SetValue(obj,Guid.NewGuid().ToString("N"));
  var route=args[2]+"/api/rooms/zone_qa_"+Guid.NewGuid().ToString("N");
  async Task<string> Poll(string command,int seq,bool ready){
    var a=Activator.CreateInstance(asm.GetType("XivCircle.ActionItem"),command,"https://example.org/video",0L,seq,Guid.NewGuid().ToString("N"),null);
    var task=(Task)type.GetMethod("Fetch",flags).Invoke(obj,new object[]{route,a,seq,ready,30000L});
    await task;
    var result=task.GetType().GetProperty("Result").GetValue(task);
    var state=result.GetType().GetProperty("State").GetValue(result);
    return (string)state.GetType().GetProperty("Phase").GetValue(state);
  }
  if(await Poll("add",0,false)!="loading"||await Poll("",1,true)!="playing"||await Poll("stop",1,false)!="idle")throw new Exception("Protocol failed");
  Console.WriteLine("PASS compiled plugin HTTP client with V2 server");
 }
}

