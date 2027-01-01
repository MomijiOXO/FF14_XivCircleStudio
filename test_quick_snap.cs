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
Console.WriteLine("PASS delayed hover, selection, no stale fallback, rearm, screen switch");
