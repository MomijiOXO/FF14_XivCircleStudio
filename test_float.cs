using System;
using System.Numerics;
using XivMediaPlayer.Windows;
void Check(bool ok){if(!ok)throw new Exception("Mismatch");}
Check(FloatLayout.Tint(0xffffffff,0)==0xffffffff);
Check(FloatLayout.Tint(0xffffffff,50)==0x80ffffff);
Check(FloatLayout.Tint(0x59251b14,50)==0x2d251b14);
Check(FloatLayout.Tint(0xff000000,100)==0x1a000000);
Check(FloatLayout.Tint(0x99ffffff,-1)==0x99ffffff);
Console.WriteLine("PASS floating transparency, idle alpha and bounds");
foreach(var screen in new[]{new Vector2(100,80),new Vector2(1920,1080),new Vector2(3840,2160)})
foreach(float aspect in new[]{16f/9,4f/3,9f/16})
foreach(float w in new[]{-100,480,6000,float.NaN}){
    var box=FloatLayout.Fit(screen,-55,5000,w,aspect);
    Check(box.Pos.X==0&&box.Pos.Y>=0&&box.Pos.X+box.Size.X<=screen.X+0.01f&&box.Pos.Y+box.Size.Y<=screen.Y+0.01f);
    Check(Math.Abs(box.Size.X/box.Size.Y-aspect)<0.001);
}
foreach(float top in new[]{0,50,310,600,810}){
    var bar=FloatLayout.PlaceBar(1080,top,270,60);
    Check(bar.Top>=0&&bar.Top+330<=1080);
    Check(bar.Top+bar.VideoOffset==top);
    Check(bar.BarOffset>=bar.VideoOffset+270||bar.VideoOffset>=bar.BarOffset+60);
}
var bottom=FloatLayout.PlaceBar(1080,810,270,60);
Check(bottom.BarOffset==0&&bottom.Top+bottom.VideoOffset==810);
var tall=FloatLayout.PlaceBar(1080,40,1000,70);
Check(tall.Top>=0&&tall.Top+tall.BarOffset+70<=1080);
Check(FloatLayout.Buttons(152,55,4)==2&&FloatLayout.Buttons(472,55,4)==8);
Check(FloatLayout.Buttons(1000,55,4)==9);
long start=0,due=0;
Check(FineTune.Repeat(10,true,true,ref start,ref due));
Check(!FineTune.Repeat(200,false,true,ref start,ref due));
Check(FineTune.Repeat(370,false,true,ref start,ref due)&&due==460);
Check(FineTune.Repeat(1510,false,true,ref start,ref due)&&due==1546);
Check(!FineTune.Repeat(1600,false,false,ref start,ref due));
Check(FineTune.Step(89.9f,1,-90,90)==90&&FineTune.Step(-90,-1,-90,90)==-90);
Check(FineTune.Step(3,0.05f,0.5f,200)==3.05f);
Console.WriteLine("PASS floating bounds, aspect, single step, delayed repeat, acceleration, release and limits");
