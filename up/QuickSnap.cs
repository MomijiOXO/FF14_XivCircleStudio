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

    // Read the visible surface at the cursor before ranking furniture. A decoration
    // without a collision mesh can otherwise let ScreenToWorld hit the wall behind it.
    internal static Vector3? CursorHit(Vector2 uv,Matrix4x4 vp,float depth,
        Vector3 eye,Vector3? collision) {
        if(!(depth>0 && depth<1) || !Matrix4x4.Invert(vp,out var inv))return collision;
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

    internal static float Score(Vector3 origin,Vector3? hit,float pixels,Vector3? camera,float yaw=0){
        if(!float.IsFinite(origin.LengthSquared()) || !float.IsFinite(yaw))return float.PositiveInfinity;
        if(hit is {} p){
            var d=p-origin;
            if(!float.IsFinite(d.LengthSquared()))return float.PositiveInfinity;
            // A shelf may be wide, but its depth is much smaller. Measure in
            // furniture coordinates so hitting an edge does not increase depth.
            float sin=MathF.Sin(yaw),cos=MathF.Cos(yaw);
            float lateral=Math.Abs(d.X*cos-d.Z*sin);
            float inward=d.X*sin+d.Z*cos;
            float behind=0;
            if(camera is {} eye){
                var view=new Vector2(p.X-eye.X,p.Z-eye.Z);
                float length=view.Length();
                if(length>.05f){
                    float facing=(view.X*sin+view.Y*cos)/length;
                    behind=Math.Abs(facing)>.55f ? -inward*Math.Sign(facing)
                        : -(d.X*view.X+d.Z*view.Y)/length;
                    if(behind>.65f)return float.PositiveInfinity;
                }
            }
            bool nearby=lateral*lateral+inward*inward<=1.44f && d.Y>=-.25f && d.Y<=2.5f;
            bool shelf=lateral<=2.4f && Math.Abs(inward)<=.65f && d.Y>=-.25f && d.Y<=4.5f;
            if(nearby || shelf){
                float screenPenalty=float.IsFinite(pixels)?Math.Min(pixels,300)*.0003f:.09f;
                float height=Math.Clamp(d.Y,0,1.5f);
                return lateral*lateral*.18f+inward*inward+Math.Max(0,behind)*1.5f
                    +.035f*height*height+screenPenalty;
            }
            if(behind>.15f)return float.PositiveInfinity;
        }
        if(!float.IsFinite(pixels)||pixels>26)return float.PositiveInfinity;
        if(hit==null && camera is {} cam)
            return Vector3.Distance(cam,origin)+pixels*.004f;
        return 0.35f+pixels*.025f;
    }
}
