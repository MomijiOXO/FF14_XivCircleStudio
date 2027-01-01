using System;
using System.Numerics;
namespace XivCircle;

internal struct QuickSnap {
    internal const int DwellMs=180;
    internal static bool Ready(long now,long since)=>now-since>=DwellMs;
    string screenId;
    nint last,selection;
    public bool Update(bool active,string screen,nint hover,nint selected) {
        if(!active||screen!=screenId)this=default;
        if(!active||string.IsNullOrEmpty(screen))return false;
        screenId=screen;
        var next=hover!=0?hover:selected!=selection?selected:0;
        selection=selected;
        if(next==0||next==last)return false;
        last=next;
        return true;
    }

    // Housing positions are placement origins, often at the foot of a furnishing.
    // Rank collision candidates near that origin and allow a narrow cursor pick
    // for decorations that have no collision mesh.
    internal static float Score(Vector3 origin,Vector3? hit,float pixels,Vector3? camera){
        if(!float.IsFinite(pixels))return float.PositiveInfinity;
        if(hit is {} p){
            var d=p-origin;
            float horizontal=d.X*d.X+d.Z*d.Z;
            if(horizontal<=1.44f && d.Y>=-0.25f && d.Y<=2.5f)
                return horizontal+0.13f*d.Y*d.Y+Math.Min(pixels,300)*0.001f;
            if(camera is {} eye && Vector3.Distance(eye,origin)>Vector3.Distance(eye,p)+0.35f)
                return float.PositiveInfinity;
        }
        return pixels<=26 ? 0.35f+pixels*0.025f : float.PositiveInfinity;
    }
}
