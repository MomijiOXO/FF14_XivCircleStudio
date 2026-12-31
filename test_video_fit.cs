using System;
using System.Numerics;
using XivCircle;

void Check(bool ok){if(!ok)throw new Exception("Video fit regression");}
void Test(float w,float h,float vw,float vh){
    var fit=VideoFit.Scale(w/h,vw/vh);
    var a=Vector2.Zero;var b=new Vector2(w,0);var c=new Vector2(w,h);var d=new Vector2(0,h);
    VideoFit.Inset(ref a,ref b,ref c,ref d,fit);
    Check(a.X>=0&&a.Y>=0&&c.X<=w&&c.Y<=h);
    Console.WriteLine($"{vw}x{vh} on {w}x{h}: left={a.X}, right={w-c.X}, top={a.Y}, bottom={h-c.Y}");
    Check(Math.Abs(a.X-(w-c.X))<0.001f && Math.Abs(a.Y-(h-c.Y))<0.001f);
    Check(Math.Abs((b.X-a.X)/(d.Y-a.Y)-vw/vh)<0.0001f);
    if(vw<vh && w>h)Check(a.X>0&&a.Y==0&&c.Y==h);
}
Test(1920,1080,1080,1920);
Test(960,540,720,1280);
Test(800,600,1080,1920);
Test(960,540,640,640);
Test(960,540,1920,1080);
Test(960,540,1920,800);
Test(540,960,1080,1920);
Check(VideoFit.Scale(16f/9,9f/16)==new Vector2(81f/256,1));
Console.WriteLine("PASS portrait centered, no clipping, equal side bars, square, landscape and ultrawide");
