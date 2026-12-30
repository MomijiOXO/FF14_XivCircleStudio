using System;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.IO;
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{
 foreach(var dir in args){
   var path=Path.Combine(dir,n.Name+".dll");
   if(File.Exists(path))return ctx.LoadFromAssemblyPath(path);
 }
 return null;
};
var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(args[0],"XivCircleStudio.dll"));
var type=asm.GetType("XivMediaPlayer.Compositing.PlacementManipulator");
var obj=Activator.CreateInstance(type);
var count=0;
type.GetMethod("Configure").Invoke(obj,new object[]{null,null,(Action)(()=>count++)});
var field=type.GetField("_dragMode",BindingFlags.NonPublic|BindingFlags.Instance);
void Drag(bool down,bool released,float x){
 type.GetMethod("HandleInput").Invoke(obj,new object[]{true,null,Vector3.Zero,Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY,1f,1f,new Vector2(x,0),false,released,down,null});
}
foreach(var released in new[]{true,false}){
 field.SetValue(obj,Enum.Parse(field.FieldType,"RotateYaw"));
 for(int i=0;i<=60;i++)Drag(true,false,i);
 var working=type.GetProperty("WorkingTransform").GetValue(obj);
 var rotation=(Vector3)working.GetType().GetProperty("RotationDegrees").GetValue(working);
 if(Math.Abs(rotation.Y-21f)>.01f)throw new Exception("Unexpected rotation");
 Drag(false,released,60);
 type.GetMethod("EndDrag").Invoke(obj,null);
 if((bool)type.GetProperty("IsDragging").GetValue(obj))throw new Exception("Stuck drag");
}
if(count!=2)throw new Exception("Duplicate or missed commit");
Console.WriteLine("PASS continuous drag, normal and missed release, one commit per drag");
var flags=BindingFlags.Static|BindingFlags.NonPublic;
var hit=asm.GetType("XivMediaPlayer.Plugin").GetMethod("IsControlArea",flags);
bool Control(float x,float y,bool menu=false)=>(bool)hit.Invoke(null,new object[]{x,y,menu});
if(Control(.5f,.5f)||!Control(.65f,.9f)||!Control(.5f,.5f,true)||!Control(.4f,.96f))throw new Exception("control hit");
var settings=asm.GetType("XivCircle.Settings");
var cfg=Activator.CreateInstance(settings);
var restore=asm.GetType("XivCircle.Controller").GetMethod("ResumeAddress",flags);
string Address()=>(string)restore.Invoke(null,new[]{cfg});
if(Address()!="")throw new Exception("default");
var server=settings.GetProperty("Server");
var mode=settings.GetProperty("ResumeMode");
server.SetValue(cfg,"http://localhost:1234/");
if(Address()!="http://localhost:1234")throw new Exception("legacy");
mode.SetValue(cfg,"off");
if(Address()!="")throw new Exception("disconnect");
mode.SetValue(cfg,"classic");
if(Address()!="http://localhost:1234")throw new Exception("classic");
foreach(var bad in new[]{"","file:///abc","https://user@example.org","http://localhost/a?x=1"}){
 server.SetValue(cfg,bad);if(Address()!="")throw new Exception("invalid server");
}
Console.WriteLine("PASS video controls and connection restore");
