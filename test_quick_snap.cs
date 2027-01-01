using System;
using System.Numerics;
using XivCircle;
var snap = new QuickSnap();
void Expect(bool match, string reason) {
    if (!match) throw new Exception(reason);
}
Expect(!snap.Update(true,"A",0,0),"wait for furniture");
Expect(snap.Update(true,"A",11,0),"hover after pressing");
Expect(!snap.Update(true,"A",11,0),"duplicate save");
Expect(snap.Update(true,"A",12,11),"prefer new hover");
Expect(!snap.Update(true,"A",0,11),"avoid jumping to stale selection");
Expect(snap.Update(true,"A",0,13),"new selection");
Expect(!snap.Update(false,"A",11,0),"release or read only");
Expect(snap.Update(true,"A",0,13),"rearm and use selected");
Expect(snap.Update(true,"B",0,13),"new screen");
Expect(!QuickSnap.Ready(1179,1000)&&QuickSnap.Ready(1180,1000),"dwell threshold");
Expect(!snap.Update(true,"",12,13),"no active screen");
var eye=new Vector3(0,1,-5);
var hit=new Vector3(0,1,0);
Expect(QuickSnap.Score(Vector3.Zero,hit,100,eye)<QuickSnap.Score(Vector3.UnitX,hit,120,eye),"nearer furniture");
Expect(float.IsInfinity(QuickSnap.Score(new(0,0,4),hit,3,eye)),"behind wall");
Expect(float.IsFinite(QuickSnap.Score(Vector3.Zero,null,12,eye)),"decoration");
Expect(float.IsInfinity(QuickSnap.Score(Vector3.Zero,null,100,eye)),"miss");
// The rear object's origin projects closer to the cursor, even though it is hidden.
Expect(QuickSnap.Score(new(.12f,0,.13f),hit,150,eye) <
       QuickSnap.Score(new(0,1,.36f),hit,1,eye),"front furniture over centered rear");
Expect(float.IsInfinity(QuickSnap.Score(new(0,1,.9f),hit,1,eye)),"rear inside old 1.2 m radius");
Expect(QuickSnap.Score(new(.1f,0,-.15f),hit,140,eye) <
       QuickSnap.Score(new(0,1,.2f),hit,0,eye),"near side of hit");
Expect(QuickSnap.Score(hit,null,21,eye)<QuickSnap.Score(hit+Vector3.UnitZ,null,0,eye),"no surface foreground");
var shelfEye=new Vector3(0,1.6f,-6);
var shelfHit=new Vector3(1.65f,3.1f,-.35f);
float shelf=QuickSnap.Score(Vector3.Zero,shelfHit,260,shelfEye);
Expect(float.IsFinite(shelf),"high wide shelf");
Expect(float.IsFinite(QuickSnap.Score(Vector3.Zero,new(0,3.1f,-.35f),float.PositiveInfinity,shelfEye)),"pivot below viewport");
Expect(float.IsFinite(QuickSnap.Score(Vector3.Zero,new(0,3.1f,.1f),260,shelfEye)),"shelf near wall");
Expect(float.IsInfinity(QuickSnap.Score(new(1.65f,0,.6f),shelfHit,10,shelfEye)),"rear behind shelf");
Expect(float.IsInfinity(QuickSnap.Score(Vector3.Zero,new(0,6,-.35f),200,shelfEye)),"upper floor");
Expect(float.IsInfinity(QuickSnap.Score(Vector3.Zero,null,float.PositiveInfinity,shelfEye)),"offscreen without hit");
var rot=Matrix4x4.CreateRotationY(MathF.PI/2);
Expect(float.IsFinite(QuickSnap.Score(Vector3.Zero,Vector3.Transform(shelfHit,rot),260,
    Vector3.Transform(shelfEye,rot),MathF.PI/2)),"rotated shelf");
Expect(float.IsInfinity(QuickSnap.Score(Vector3.Zero,new(0,3.1f,-1.7f),260,shelfEye)),"no depth expansion");
Console.WriteLine("PASS tall, wide, rotated, offscreen base and near-wall shelves");
var projection=Matrix4x4.CreateLookAt(eye,hit,Vector3.UnitY)*Matrix4x4.CreatePerspectiveFieldOfView(1,1,.1f,100);
var clip=Vector4.Transform(new Vector4(hit,1),projection);
var uv=new Vector2(.5f);
var rear=hit+Vector3.UnitZ;
var depth=clip.Z/clip.W;
Expect(Vector3.Distance(QuickSnap.CursorHit(uv,projection,depth,eye,rear).Value,hit)<.001f,"non-colliding foreground");
Expect(QuickSnap.CursorHit(uv,projection,0,eye,rear)==rear,"no depth");
Expect(QuickSnap.CursorHit(uv,projection,depth,eye,hit-Vector3.UnitZ)==hit-Vector3.UnitZ,"closer collision");
Expect(QuickSnap.CursorHit(uv,projection,depth,eye,rear+Vector3.UnitX)==rear+Vector3.UnitX,"stale view");
Expect(float.IsInfinity(QuickSnap.Score(new(0,1,-1),hit,0,new Vector3(0,1,5))),"reverse view");
Expect(float.IsInfinity(QuickSnap.Score(new(-1,1,0),hit,0,new Vector3(5,1,0))),"side view");
Console.WriteLine("PASS foreground depth, hidden pivots, side and reverse views, collision fallback");
Console.WriteLine("PASS delayed hover, selection, no stale fallback, rearm, screen switch");
