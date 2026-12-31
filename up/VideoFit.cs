using System;
using System.Numerics;

namespace XivCircle;

internal static class VideoFit {
    public static Vector2 Scale(float screen,float video){
        if(!float.IsFinite(screen)||!float.IsFinite(video)||screen<=0||video<=0||
            MathF.Abs(screen-video)<=0.005f*MathF.Max(screen,video))return Vector2.One;
        return video<screen?new Vector2(video/screen,1):new Vector2(1,screen/video);
    }
    public static void Inset(ref Vector2 a,ref Vector2 b,ref Vector2 c,ref Vector2 d,Vector2 fit){
        static void Trim(ref Vector2 p,ref Vector2 q,float fraction){
            var delta=(q-p)*((1-fraction)*0.5f);
            p+=delta;q-=delta;
        }
        if(fit.X<1){Trim(ref a,ref b,fit.X);Trim(ref d,ref c,fit.X);}
        if(fit.Y<1){Trim(ref a,ref d,fit.Y);Trim(ref b,ref c,fit.Y);}
    }
}
