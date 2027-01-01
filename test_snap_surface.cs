using System;
using System.Numerics;
using XivCircle;
var eye=new Vector3(2,3,-5);
if(!SnapSurface.ValidHit(eye+Vector3.UnitZ*.1f,eye))throw new Exception("near hit");
foreach(var miss in new[]{eye,new Vector3(float.NaN),new Vector3(100,0,0)})
    if(SnapSurface.ValidHit(miss,eye))throw new Exception("invalid hit");
var ring=new Vector3?[8];
var point=new Vector3(1,2,3);
int cases=0;
foreach(float yaw in new[]{0f,.4f,1.57f,2.8f,-1.2f})
foreach(float pitch in new[]{0f,.3f,-.6f,MathF.PI/2,-MathF.PI/2})
foreach(float skew in new[]{-5f,0f,4f})
foreach(float width in new[]{1f,4f,12f}){
    var m=Matrix4x4.CreateFromYawPitchRoll(yaw,pitch,0);
    var n=Vector3.Transform(Vector3.UnitZ,m);
    var right=Vector3.Transform(Vector3.UnitX,m);
    var up=Vector3.Transform(Vector3.UnitY,m);
    var cam=point+n*3+right*skew+up;
    for(int i=0;i<8;i++){
        float a=i*MathF.PI/4;
        ring[i]=point+.12f*(right*MathF.Cos(a)-up*MathF.Sin(a));
    }
    ring[1]=point+n*2;
    var size=new Vector2(width,width*.5625f);
    if(!SnapSurface.Align(point,cam,ring,size,out var center,out var angles))
        throw new Exception("flat surface rejected");
    if(Vector3.Cross(center-point,cam-point).Length()>.001f)throw new Exception("cursor drift");
    var r=angles*(MathF.PI/180);
    var rot=Matrix4x4.CreateFromYawPitchRoll(r.Y,r.X,r.Z);
    if(Vector3.Dot(Vector3.Transform(Vector3.UnitZ,rot),n)<.9999f)throw new Exception("wrong facing");
    foreach(float x in new[]{-.5f,.5f})
    foreach(float y in new[]{-.5f,.5f}){
        var corner=center+Vector3.Transform(new Vector3(size.X*x,size.Y*y,0),rot);
        if(Vector3.Dot(corner-point,n)<.03f)throw new Exception("corner inside wall");
    }
    cases++;
}
for(int i=0;i<8;i++){
    float a=i*MathF.PI/4;
    ring[i]=point+.12f*(Vector3.UnitY*MathF.Sin(a)+(i<4?Vector3.UnitX:Vector3.UnitZ)*MathF.Cos(a));
}
if(SnapSurface.Align(point,eye,ring,new(4,2),out _,out _))throw new Exception("ambiguous corner");
Console.WriteLine($"PASS {cases} surface orientations, camera angles and sizes, all corners clear, ambiguous seam rejected");
foreach(var degrees in new[]{Vector3.Zero,new Vector3(0,90,0),new Vector3(35,-47,0)}){
    var rad=degrees*MathF.PI/180;
    var m=Matrix4x4.CreateFromYawPitchRoll(rad.Y,rad.X,0);
    var n=Vector3.Transform(Vector3.UnitZ,m);
    var right=Vector3.Transform(Vector3.UnitX,m);
    var up=Vector3.Transform(Vector3.UnitY,m);
    var cam=point+n*5+right*1.5f;
    Vector3 Place(float width,bool coarseOnly=false){
        var start=point+(cam-point)*(.035f/5);
        Vector3? Probe(Vector3 p,bool coarse){
            if(coarseOnly && !coarse)return null;
            var x=Vector3.Dot(p-point,right);
            var y=Vector3.Dot(p-point,up);
            float d=x>.65f && x<1.1f ? .34f : 0;
            if(x>1.5f && y>.75f)d=.58f;
            if(x<-.5f)d=2.5f;
            return cam+(p-cam)*((5-d)/Vector3.Dot(cam-p,n));
        }
        if(!SnapSurface.ClearObstacles(point,cam,degrees,new(width,2),ref start,Probe))
            throw new Exception("unexpected rejection");
        if(Vector3.Cross(start-point,cam-point).Length()>.001f)throw new Exception("cursor moved");
        return start;
    }
    if(Math.Abs(Vector3.Dot(Place(1)-point,n)-.035f)>.001f)throw new Exception("outside panel");
    foreach(bool sparse in new[]{false,true})
        if(Math.Abs(Vector3.Dot(Place(2.5f,sparse)-point,n)-.375f)>.001f)throw new Exception("interior pillar");
    if(Math.Abs(Vector3.Dot(Place(4)-point,n)-.615f)>.001f)throw new Exception("highest corner");
}
Console.WriteLine("PASS interior pillar, rotated and tilted panels, sparse fallback, highest corner and cursor alignment");
