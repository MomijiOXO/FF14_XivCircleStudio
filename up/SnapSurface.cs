using System;
using System.Numerics;
namespace XivCircle;

internal static class SnapSurface {
    // Keep the center on the cursor ray. A small gap avoids coplanar flicker
    // without letting unrelated geometry at the panel edges move the center.
    internal static Vector3? Place(Vector3? hit,Vector3? eye){
        if(hit is not {} point || eye is not {} camera)return null;
        var ray=point-camera;
        float distance=ray.Length();
        if(!(distance>.05f && distance<=80f))return null;
        return point-ray*(Math.Min(.035f,distance*.1f)/distance);
    }
}
