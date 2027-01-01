using System;
using System.Numerics;
using XivCircle;

foreach (float pitch in new[] { -90f, -30f, 0f, 30f, 90f })
foreach (float yaw in new[] { -725f, -180f, -90f, 0f, 35.25f, 180f, 390f }) {
    var first = new Vector3(pitch,yaw,12f);
    var flip = ScreenRotation.FlipFacing(first);
    var back = ScreenRotation.FlipFacing(flip);
    if (flip.X != pitch || flip.Z != first.Z || Math.Abs(flip.Y)>180 ||
        Math.Abs((flip.Y-yaw)%360)!=180 || (back.Y-yaw)%360!=0 ||
        back.X!=pitch || back.Z!=first.Z)
        throw new Exception($"Unexpected rotation {first} -> {flip} -> {back}");
}
Console.WriteLine("PASS 35 rotations: reverse yaw, preserve pitch/roll and restore facing");
