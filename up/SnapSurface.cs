using System;
using System.Numerics;
namespace XivCircle;

internal static class SnapSurface {
    // Validate the center before starting the dwell timer.
    internal static bool ValidHit(Vector3 point,Vector3 camera){
        float distance=Vector3.Distance(point,camera);
        return distance>.05f && distance<=80f;
    }

    // Probe sight lines across the projected panel, including the interior.
    // Moving along the original cursor ray keeps the aim fixed. The projection
    // grows as the screen moves closer, so check the new footprint as well.
    internal static bool ClearObstacles(Vector3 point,Vector3 camera,Vector3 angles,
        Vector2 size,ref Vector3 center,Func<Vector3,bool,Vector3?> sample){
        var radians=angles*(MathF.PI/180);
        var matrix=Matrix4x4.CreateFromYawPitchRoll(radians.Y,radians.X,0);
        var n=Vector3.Transform(Vector3.UnitZ,matrix);
        var right=Vector3.Transform(Vector3.UnitX,matrix)*size.X;
        var up=Vector3.Transform(Vector3.UnitY,matrix)*size.Y;
        var view=camera-point;
        float distance=Vector3.Dot(view,n);
        float gap=Vector3.Dot(center-point,n);
        if(!(distance>0 && gap>0))return false;
        // Limit clearance to nearby relief, not distant objects in the room.
        float reach=Math.Clamp(Math.Max(size.X,size.Y)*.35f,.6f,1.5f);
        float offset=gap;
        for(int pass=0;pass<3;pass++){
            float next=offset;
            for(int y=0;y<=32;y++){
                var row=center+up*(y/32f-.5f);
                for(int x=0;x<=64;x++){
                    var probe=row+right*(x/64f-.5f);
                    if(sample(probe,x%4==0 && y%4==0) is not {} hit)continue;
                    float depth=Vector3.Dot(hit-point,n);
                    if(depth>0 && depth<=reach)next=Math.Max(next,depth+gap);
                }
            }
            if(next-offset<.003f)return true;
            if(next>=distance*.8f)return false;
            offset=next;
            center=point+view*(offset/distance);
        }
        return true;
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
