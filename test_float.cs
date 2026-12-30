using System;
using System.Numerics;
using XivMediaPlayer.Windows;
void Check(bool ok){if(!ok)throw new Exception("Mismatch");}
foreach(var screen in new[]{new Vector2(100,80),new Vector2(1920,1080),new Vector2(3840,2160)})
foreach(float aspect in new[]{16f/9,4f/3,9f/16})
foreach(float w in new[]{-100,480,6000,float.NaN}){
    var box=FloatLayout.Fit(screen,-55,5000,w,aspect);
    Check(box.Pos.X==0&&box.Pos.Y>=0&&box.Pos.X+box.Size.X<=screen.X+0.01f&&box.Pos.Y+box.Size.Y<=screen.Y+0.01f);
    Check(Math.Abs(box.Size.X/box.Size.Y-aspect)<0.001);
}
long start=0,due=0;
Check(FineTune.Repeat(10,true,true,ref start,ref due));
Check(!FineTune.Repeat(200,false,true,ref start,ref due));
Check(FineTune.Repeat(370,false,true,ref start,ref due)&&due==460);
Check(FineTune.Repeat(1510,false,true,ref start,ref due)&&due==1546);
Check(!FineTune.Repeat(1600,false,false,ref start,ref due));
Check(FineTune.Step(89.9f,1,-90,90)==90&&FineTune.Step(-90,-1,-90,90)==-90);
Check(FineTune.Step(3,0.05f,0.5f,200)==3.05f);
Console.WriteLine("PASS floating bounds, aspect, single step, delayed repeat, acceleration, release and limits");
