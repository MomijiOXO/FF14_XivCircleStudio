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
var profileType=asm.GetType("XivCircle.GroupProfile");
var profile=System.Text.Json.JsonSerializer.Deserialize("{\"Nickname\":\"legacy\"}",profileType);
string groupId=new string('a',32), uid=new string('b',64);
string Label(string method,string id)=>(string)profileType.GetMethod(method).Invoke(profile,new object[]{id});
Dictionary<string,string> Values(string field)=>(Dictionary<string,string>)profileType.GetProperty(field).GetValue(profile);
Values("Codes")[groupId]="ABCDEFGH2345";
if(Label("GroupLabel",groupId)!="ABCDEFGH2345"||Label("MemberLabel",uid)!="bbbbbbbb")throw new Exception("Wrong defaults");
profileType.GetProperty("All").SetValue(profile,true);
profileType.GetProperty("Managed").SetValue(profile,"managed");
profileType.GetProperty("Selected").SetValue(profile,"playing");
Values("GroupNotes")[groupId]="周末";
Values("MemberNotes")[uid]="朋友";
string secondGroup=new string('c',32);
bool Taken(string id,string note)=>(bool)profileType.GetMethod("GroupNoteTaken").Invoke(profile,
    new object[]{id,note,new[]{groupId,secondGroup}});
Values("GroupNotes")[secondGroup]="Movie";
if(!Taken(secondGroup," 周末 ")||!Taken(groupId,"movie")||Taken(groupId,"周末")||
   Taken(secondGroup,"朋友")||Taken(secondGroup,"   "))throw new Exception("Group note validation failed");
Values("GroupNotes").Remove(secondGroup);
if(Taken(groupId,"Movie"))throw new Exception("Note still reserved after reset");
Console.WriteLine("PASS unique group notes, trim, case, self, member independence and reset");
Values("Codes")[groupId]="ZXCVBNMQ2345";
profile=System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(profile,profileType),profileType);
if(Label("GroupLabel",groupId)!="周末"||Label("MemberLabel",uid)!="朋友")throw new Exception("Lost local notes");
if(!(bool)profileType.GetProperty("All").GetValue(profile)||
    (string)profileType.GetProperty("Managed").GetValue(profile)!="managed"||
    (string)profileType.GetProperty("Selected").GetValue(profile)!="playing")throw new Exception("Mixed scopes");
var additional=asm.GetType("XivCircle.Controller").GetMethod("AdditionalScopes",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
HashSet<string> Views(string focus)=>(HashSet<string>)additional.Invoke(null,new object[]{focus,new[]{"a","b","b","outsider"},new[]{"a","b","empty"}});
if(!Views("").SetEquals(new[]{"a","b"})||!Views("a").SetEquals(new[]{"","b"}))throw new Exception("Visibility mismatch");
Console.WriteLine("PASS independent management, viewing, all scopes, duplicate and unauthorized filters");
Values("GroupNotes").Clear();
Values("MemberNotes").Clear();
if(Label("GroupLabel",groupId)!="ZXCVBNMQ2345"||Label("MemberLabel",uid)!="bbbbbbbb")throw new Exception("Reset failed");
Console.WriteLine("PASS migration, default labels, local notes, rotation and reset");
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
