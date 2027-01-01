using System;
using System.Numerics;
using XivCircle;
static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
var eye=new Vector3(0,1,-6);
var origin=new Vector3(0,1,0);
float? Case(Vector3 start,Vector3 dir,float length){
    if(dir.Y<-.5f)return null;
    float depth=start.X>1.45f && start.Y>1.76f ? .76f : .22f;
    return -start.Z-depth;
}
Vector3 Place(Vector2 size)=>SnapSurface.Place(origin,0,size,eye,null,Case,null);
var small=Place(new(2,1));
var wide=Place(new(3,1));
var big=Place(new(3,1.6f));
Check(small.Z<-.22f && small.Z>-.31f && wide.Z>-.31f,"flat face");
Check(big.Z<-.76f && big.Z>-.86f,"corner projection");
Check(big.X==0 && big.Y==origin.Y,"preserve center");
var side=SnapSurface.Place(origin,MathF.PI/2,new(3,2),new Vector3(6,1,0),null,
    (s,d,l)=>d.X<-.9f?s.X-.5f:null,null);
Check(side.X>.5f && Math.Abs(side.Z)<.001f,"rotated side towards camera");
var empty=SnapSurface.Place(origin,0,new(3,2),eye,null,(s,d,l)=>null,null);
Check(empty.Z<0 && empty.Z> -1,"fallback");
var floor=SnapSurface.Place(Vector3.Zero,0,new(3,2),eye,null,(s,d,l)=>d.Y<-.9f?s.Y:null,null);
Check(floor.Y>=1 && floor.Y<1.1f,"bottom clears floor");
var mesh=SnapSurface.Place(origin,0,new(3,2),eye,null,Case,
    (center,right,front,size,reach)=>1.1f);
Check(mesh.Z< -1.1f,"visible mesh protrusion");
var vp=Matrix4x4.CreateLookAt(eye,origin,Vector3.UnitY)*Matrix4x4.CreatePerspectiveFieldOfView(1,1,.1f,100);
var clip=Vector4.Transform(new Vector4(0,1,-.85f,1),vp);
var distance=SnapSurface.VisibleDepth(origin,Vector3.UnitX,-Vector3.UnitZ,new(3,2),2,vp,400,400,
    (x,y)=>x==202&&y==202?clip.Z/clip.W:0);
Check(Math.Abs(distance-.85f)<.01f,"unproject mesh");
var back=SnapSurface.Place(origin,0,new(2,1),new Vector3(0,1,4),null,
    (s,d,l)=>d.Z<-.9f?s.Z-.35f:null,null);
Check(back.Z>.35f && back.Z<.42f,"back side");
var atCursor=SnapSurface.Place(origin,0,new(2,1),eye,new Vector3(0,1,-.7f),Case,null);
Check(atCursor.Z<-.7f,"mouse surface");
var outside=SnapSurface.Place(origin,0,new(2,1),eye,new Vector3(2,1,-1),Case,null);
Check(outside==small,"outside furniture");
var high=new Vector3(1.85f,3.6f,-.32f);
var top=SnapSurface.Place(Vector3.Zero,0,new(1,.6f),eye,high,
    (s,d,l)=>d.Y<-.5f?.1f:null,null);
Check(top.Z<high.Z && top.Y>3.5f && Vector3.Cross(top-eye,high-eye).Length()<.001f,"center at shelf edge along cursor ray");
var low=new Vector3(-.3f,.25f,-.3f);
var bottom=SnapSurface.Place(Vector3.Zero,0,new(3,2),eye,low,
    (s,d,l)=>d.Y<-.5f?.1f:null,null);
Check(bottom.Y<.3f && Vector3.Cross(bottom-eye,low-eye).Length()<.001f,"low cursor overrides floor lift");
var pivot=new Vector3(.3f,2,1.7f);
var angle=SnapSurface.Place(Vector3.Zero,MathF.PI/2,new(1,1),new Vector3(6,2,1.7f),pivot,
    (s,d,l)=>s.Z>2 && d.X<-.9f?s.X-.6f:null,null);
Check(angle.X>.6f && angle.Y==2 && angle.Z==1.7f,"sample protrusions around rotated cursor");
var near=SnapSurface.Place(origin,0,new(3,2),new Vector3(0,1,-.6f),null,
    (s,d,l)=>null,null);
Check(near.Z>-.6f,"avoid passing camera");
float Sample(Vector3 world){
    var q=Vector4.Transform(new Vector4(world,1),vp);
    int px=(int)((q.X/q.W+1)*200),py=(int)((1-q.Y/q.W)*200);
    return SnapSurface.VisibleDepth(origin,Vector3.UnitX,-Vector3.UnitZ,new(3,1.6f),2,vp,400,400,
        (x,y)=>Math.Abs(x-px)<=2&&Math.Abs(y-py)<=2?q.Z/q.W:0);
}
Check(Sample(new(0,0,-1))<0,"floor below panel");
Check(Sample(new(2,1,-.7f))<0,"adjacent furniture outside panel");
Check(Sample(new(0,1,-3))<0,"distant foreground");
Check(Sample(new(0,1,1))<0,"background");
Console.WriteLine("PASS surface, width/height, corner, orientation, fallback, floor, mesh and depth reconstruction");
