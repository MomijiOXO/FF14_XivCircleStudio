using System;
using System.Numerics;
namespace XivCircle;

internal struct QuickSnap {
    internal const int DwellMs=180;
    internal static bool Ready(long now,long since)=>now-since>=DwellMs;
    private string screen;
    private Vector2 mouse;
    private Vector3 surface;
    private long since;
    private bool placed;
    internal bool Locked(string id)=>placed && screen==id;

    internal bool Confirm(string id,Vector2 pixel,Vector3 point,long now){
        if(Locked(id))return false;
        if(screen!=id || Vector2.DistanceSquared(mouse,pixel)>36 ||
           Vector3.DistanceSquared(surface,point)>.01f){
            screen=id;
            mouse=pixel;
            surface=point;
            since=now;
            placed=false;
            return false;
        }
        return placed=Ready(now,since);
    }

    internal static Vector3? CursorHit(Vector2 uv,Matrix4x4 vp,float depth,
        Vector3 eye,Vector3? collision) {
        if(!Matrix4x4.Invert(vp,out var inv))return collision;
        return FromDepth(uv,inv,depth,eye,collision);
    }

    internal static Vector3? FromDepth(Vector2 uv,Matrix4x4 inv,float depth,
        Vector3 eye,Vector3? collision) {
        if(!(depth>0 && depth<1))return collision;
        var h=Vector4.Transform(new Vector4(uv.X*2-1,1-uv.Y*2,depth,1),inv);
        if(!(h.W>0))return collision;
        var visible=new Vector3(h.X,h.Y,h.Z)/h.W;
        float distance=Vector3.Distance(visible,eye);
        if(!(distance>0.05f && distance<=80))return collision;
        if(collision is {} p){
            var ray=p-eye;
            // Ignore an older depth sample if the view has turned since readback.
            if(distance>=ray.Length() || Vector3.Dot(visible-eye,ray)<0.999f*distance*ray.Length())
                return collision;
        }
        return visible;
    }

}
