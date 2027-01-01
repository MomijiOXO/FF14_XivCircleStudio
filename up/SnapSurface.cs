using System;
using System.Numerics;
namespace XivCircle;

internal static class SnapSurface {
    // Validate the center before starting the dwell timer.
    internal static bool ValidHit(Vector3 point,Vector3 camera){
        float distance=Vector3.Distance(point,camera);
        return distance>.05f && distance<=80f;
    }

    // Ring order: E, SE, S, SW, W, NW, N, NE. Opposite samples form
    // tangents. Require agreement across the patch, not just one triangle.
    internal static bool Align(Vector3 point,Vector3 camera,ReadOnlySpan<Vector3?> ring,
        Vector2 size,out Vector3 center,out Vector3 rotation){
        center=rotation=default;
        if(ring.Length!=8 || !ValidHit(point,camera) || !float.IsFinite(size.LengthSquared()))return false;
        var view=camera-point;
        float distance=view.Length();
        float radius=Math.Clamp(distance*.08f,.25f,2f);
        Span<Vector3> tangents=stackalloc Vector3[4];
        int count=0;
        for(int i=0;i<4;i++){
            if(ring[i] is not {} a || ring[i+4] is not {} b ||
               !(Vector3.Distance(a,point)<radius && Vector3.Distance(b,point)<radius))continue;
            var delta=a-b;
            if(delta.LengthSquared()>1e-8f)tangents[count++]=Vector3.Normalize(delta);
        }
        Vector3 normal=default;
        float best=float.PositiveInfinity;
        for(int i=0;i<count;i++)
        for(int j=i+1;j<count;j++){
            var cross=Vector3.Cross(tangents[i],tangents[j]);
            if(cross.LengthSquared()<.04f)continue;
            var n=Vector3.Normalize(cross);
            int votes=0;
            float error=0;
            foreach(var sample in ring){
                if(sample is not {} p)continue;
                var d=p-point;
                float len=d.Length();
                if(!(len>.0001f && len<radius))continue;
                float miss=Math.Abs(Vector3.Dot(n,d));
                if(miss>.001f+.035f*len)continue;
                votes++;
                error+=miss/len;
            }
            if(votes<6 || error+8-votes>=best)continue;
            best=error+8-votes;
            normal=n;
        }
        if(Vector3.Dot(normal,view)<0)normal=-normal;
        float perpendicular=Vector3.Dot(normal,view);
        if(perpendicular<distance*.1f)return false;
        // Match WorldScreenTransform.PlaceLookingAt. On horizontal surfaces
        // use the camera bearing to keep text upright.
        float yaw=MathF.Atan2(normal.X,normal.Z);
        if(Math.Abs(normal.Y)>.99999f)yaw=MathF.Atan2(view.X,view.Z);
        float pitch=-MathF.Asin(Math.Clamp(normal.Y,-1,1));
        rotation=new Vector3(pitch,yaw,0)*(180f/MathF.PI);
        var matrix=Matrix4x4.CreateFromYawPitchRoll(yaw,pitch,0);
        float extent=.5f*(size.X*Math.Abs(Vector3.Dot(normal,Vector3.Transform(Vector3.UnitX,matrix)))+
                           size.Y*Math.Abs(Vector3.Dot(normal,Vector3.Transform(Vector3.UnitY,matrix))));
        float gap=extent+Math.Clamp(size.Length()*.008f,.035f,.12f);
        if(gap>=perpendicular*.8f)return false;
        center=point+view*(gap/perpendicular);
        return true;
    }
}
