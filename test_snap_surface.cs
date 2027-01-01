using System;
using System.Numerics;
using XivCircle;
var eye=new Vector3(2,3,-5);
foreach(var p in new[]{new Vector3(-3,5,1),new Vector3(4,0,2),new Vector3(15,8,30),new Vector3(2,3,-4.9f)}){
    var center=SnapSurface.Place(p,eye).Value;
    if(Vector3.Cross(center-eye,p-eye).Length()>.001f ||
       Vector3.Distance(center,eye)>=Vector3.Distance(p,eye) ||
       Vector3.Distance(center,p)>.036f)throw new Exception("cursor projection");
}
foreach(var miss in new Vector3?[]{null,eye,new Vector3(float.NaN),new Vector3(100,0,0)})
    if(SnapSurface.Place(miss,eye)!=null)throw new Exception("invalid hit");
if(SnapSurface.Place(Vector3.Zero,null)!=null)throw new Exception("no camera");
Console.WriteLine("PASS wall, ground, outdoor, near, invalid and missing surface");
