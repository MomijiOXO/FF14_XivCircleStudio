using System;
using System.IO;
using System.Runtime.Loader;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections;
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{
    string path=Path.Combine(args[1],n.Name+".dll");
    return File.Exists(path)?ctx.LoadFromAssemblyPath(path):null;
};
var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
var type=asm.GetType("XivMediaPlayer.Networking.ServerClient");
using var client=(IDisposable)Activator.CreateInstance(type,args.Length>3?new object[]{args[2],null,"groups/"+args[3]+"/",args[4]}:new object[]{args[2],null});
var tvType=asm.GetType("XivMediaPlayer.Networking.Models.TvPlacement");
var tv=Activator.CreateInstance(tvType);
string key="zone_xcs1_test",id=(string)tvType.GetProperty("Id").GetValue(tv);
tvType.GetProperty("LocationKey").SetValue(tv,key);
tvType.GetProperty("ScaleX").SetValue(tv,4f);
tvType.GetProperty("ScaleY").SetValue(tv,2f);
async Task<object> Call(string method,params object[] data){
 var task=(Task)type.GetMethod(method).Invoke(client,data);
 await task;
 return task.GetType().GetProperty("Result").GetValue(task);
}
async Task<IList> Read()=> (IList)await Call("GetTvsBatchAsync",new List<string>{key});
if((await Read()).Count!=0)throw new Exception("Unexpected initial screen");
await Call("RegisterTvAsync",key,tv,true);
var rows=await Read();
if(rows.Count!=1 || (string)tvType.GetProperty("Id").GetValue(rows[0])!=id)throw new Exception("ID mismatch");
await Call("RegisterTvAsync",key,tv,false);
if((await Read()).Count!=1)throw new Exception("Duplicate");
await Call("DeleteTvAsync",key,id,"test",true);
if((await Read()).Count!=0)throw new Exception("Delete failed");
Console.WriteLine("PASS compiled Studio client, initial empty room, create, poll, update and delete");
