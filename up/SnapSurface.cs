using System;
using System.Numerics;
namespace XivCircle;

internal static class SnapSurface {
    internal delegate float? Cast(Vector3 start,Vector3 direction,float length);
    internal delegate float Mesh(Vector3 center,Vector3 right,Vector3 front,Vector2 size,float reach);

    internal static bool OnFurniture(Vector3 anchor,float yaw,Vector3 point){
        var d=point-anchor;
        float sin=MathF.Sin(yaw),cos=MathF.Cos(yaw);
        float lateral=Math.Abs(d.X*cos-d.Z*sin), inward=d.X*sin+d.Z*cos;
        return d.Y>=-.25f && ((d.Y<=2.5f && lateral*lateral+inward*inward<=1.44f)
            || (d.Y<=4.5f && lateral<=2.4f && Math.Abs(inward)<=.65f));
    }

    internal static Vector3 Place(Vector3 anchor,float yaw,Vector2 size,Vector3? eye,
        Vector3? pointer,Cast cast,Mesh mesh){
        if(!float.IsFinite(size.LengthSquared())||size.X<=0||size.Y<=0)return anchor;
        var right=new Vector3(MathF.Cos(yaw),0,-MathF.Sin(yaw));
        var front=new Vector3(right.Z,0,-right.X);
        bool aimed=pointer.HasValue && OnFurniture(anchor,yaw,pointer.Value);
        var center=aimed?pointer.Value:anchor;
        float cameraDepth=eye is {} e ? Vector3.Dot(e-center,front) : 10f;
        if(cameraDepth<0)front=-front;
        float reach=Math.Clamp(Math.Max(size.X,size.Y)*.65f,1.5f,3f);
        if(Math.Abs(cameraDepth)>.4f) reach=Math.Min(reach,Math.Abs(cameraDepth)-.2f);
        float gap=Math.Clamp(size.Length()*.012f,.025f,.08f);
        // Floor-standing objects often have their origin at ground level.
        float half=size.Y*.5f;
        if(!aimed && cast(anchor+Vector3.UnitY*.1f,-Vector3.UnitY,half+.13f) is float down &&
           down>=0 && down<=half+.13f)
            center.Y+=Math.Max(0,half+.13f-down);

        float depth=aimed?0:-1;
        // Even interval counts include the center and all four corners.
        int nx=2*Math.Clamp((int)Math.Ceiling(size.X/.5f),2,8);
        int ny=2*Math.Clamp((int)Math.Ceiling(size.Y/.5f),2,6);
        for(int y=0;y<=ny;y++){
            var row=center+Vector3.UnitY*((y/(float)ny-.5f)*size.Y);
            for(int x=0;x<=nx;x++){
                var start=row+right*((x/(float)nx-.5f)*size.X)+front*reach;
                if(cast(start,-front,reach+.05f) is float dist && dist>=0 && dist<=reach+.05f)
                    depth=Math.Max(depth,Math.Max(0,reach-dist));
            }
        }
        if(mesh!=null){
            float visible=mesh(center,right,front,size,reach);
            if(visible>=0 && visible<=reach)depth=Math.Max(depth,visible);
        }
        if(depth<0)depth=Math.Clamp(size.Length()*.1f,.15f,.65f);
        float offset=Math.Min(depth,reach)+gap;
        // Keep the projected center on the cursor even at oblique angles.
        if(aimed && eye is {} camera && Math.Abs(cameraDepth)>.001f)
            return Vector3.Lerp(center,camera,Math.Min(offset/Math.Abs(cameraDepth),.95f));
        return center+front*offset;
    }

    // Include visible details missing from collision meshes. Use the existing CPU
    // depth snapshot, never request a synchronous GPU readback.
    internal static float VisibleDepth(Vector3 center,Vector3 right,Vector3 front,Vector2 size,
        float reach,Matrix4x4 vp,int width,int height,Func<int,int,float> read){
        if(width<=0||height<=0||!Matrix4x4.Invert(vp,out var inv))return -1;
        float best=-1;
        int step=4*Math.Max(1,(int)Math.Ceiling(Math.Sqrt((double)width*height/4000000)));
        for(int y=2;y<height;y+=step){
            float v=1-2f*y/height;
            for(int x=2;x<width;x+=step){
                float z=read(x,y);
                if(!(z>0 && z<1))continue;
                var h=Vector4.Transform(new Vector4(2f*x/width-1,v,z,1),inv);
                if(!(h.W>0))continue;
                var delta=new Vector3(h.X,h.Y,h.Z)/h.W-center;
                if(Math.Abs(delta.Y)>size.Y*.5f+.012f ||
                   Math.Abs(Vector3.Dot(delta,right))>size.X*.5f+.012f)continue;
                float d=Vector3.Dot(delta,front);
                if(d>=0 && d<=reach && d>best)best=d;
            }
        }
        return best;
    }
}
