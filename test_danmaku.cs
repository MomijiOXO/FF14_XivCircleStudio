using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using XivCircle;
static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
var settings=new DanmakuOptions();
Check(!settings.Enabled,"opt-in");
var xml=Encoding.UTF8.GetBytes("<i><d p='2,4,25,255,0,0,x,2'>下</d><d p='0,5,25,16777215,0,0,x,1'>顶部</d><d p='2,4,25,255,0,0,x,2'>重复</d><d p='0,1,25,65280,0,0,x,3'>滚动</d><d p='3,7,25,1'>skip</d><d p='NaN,1,25,1'>skip</d></i>");
using var compressed=new MemoryStream();
using(var deflate=new DeflateStream(compressed,CompressionLevel.Fastest,true))deflate.Write(xml);
var rows=DanTimeline.Read(xml);
Check(rows.Length==3&&rows[0].Text=="顶部"&&rows[2].Start==2000,"XML ordering and filtering");
Check(DanTimeline.Read(compressed.ToArray()).SequenceEqual(rows),"compressed XML");
settings.Enabled=true;settings.Density=100;
var style=settings.Style(960,540);
var lanes=DanTimeline.Arrange(rows,style,_=>100,default);
Check(lanes.Select(x=>x.Y).Distinct().Count()==3,"independent rows");
Check(lanes[1].X(style,1000)<lanes[1].X(style,0)&&lanes[0].X(style,1000)==430,"movement");
Check(DanTimeline.Arrange(rows,style with{Scroll=false,Bottom=false},_=>100,default).Length==1,"switches");
var burst=Enumerable.Range(0,500).Select(i=>new DanItem(i*100,1,0xffffff,"弹幕")).ToArray();
var plan=DanTimeline.Arrange(burst,style,_=>120,default);
foreach(var lane in plan.GroupBy(x=>x.Y)){
    DanSlot last=null;
    foreach(var slot in lane){
        if(last!=null)Check(last.X(style,slot.Item.Start)+last.Width<=style.W,"overlap");
        last=slot;
    }
}
Console.WriteLine("PASS XML, raw DEFLATE, deduplication, modes, timeline, dense lanes");
var layout=new DanOverlay.Layout(rows,style,default);
var pixels=new byte[960*540*4];
async Task Frame(long ms){
    Array.Clear(pixels);
    for(int i=0;i<400;i++){
        if(layout.Refresh(ms)){layout.Draw(pixels,ms,100);return;}
        await Task.Delay(5);
    }
    throw new Exception("render timeout");
}
await Frame(1000);
Check(pixels.Any(x=>x>0),"rasterized");
var first=pixels.ToArray();
Array.Clear(pixels);
layout.Draw(pixels,1000,100);
Check(first.SequenceEqual(pixels),"pause");
Array.Clear(pixels);layout.Draw(pixels,1000,0);
Check(pixels.All(x=>x==0),"zero opacity");
await Frame(50000);
Check(pixels.All(x=>x==0),"seek forward");
await Frame(1000);
Check(first.SequenceEqual(pixels),"seek back");
Console.WriteLine("PASS outlined glyphs, pause, opacity and seeking");
using(var clock=new DanOverlay()){
    Check(clock.Clock(1000,980,true,0)==1000,"timeline tracking");
    Check(clock.Clock(9000,980,true,8000)==1430,"stall");
    Check(clock.Clock(500,980,false,8200)==500,"pause and seek");
}
using(var smooth=new DanOverlay()){
    long prev=smooth.Clock(1000,1000,true,0);
    for(int i=1;i<=180;i++){
        long ms=i*16, decoder=1000+ms/240*240;
        long t=smooth.Clock(1000+ms+(i%40<20?0:-120),decoder,true,ms);
        Check(t>prev&&t-prev<=19,"smooth forward motion at "+ms);
        prev=t;
    }
    Check(smooth.Clock(200,200,true,2900)==200,"backward seek");
    Console.WriteLine("PASS monotonic motion under clock jitter, explicit seek");
}
if(args.Length==1){
    using var overlay=new DanOverlay();
    var url=args[0];
    for(int i=0;i<250;i++){
        overlay.Update(settings,url,720,true,false);
        if(!overlay.Status.Contains("正在"))break;
        await Task.Delay(50);
    }
    Console.WriteLine(overlay.Status);
    Check(overlay.Status.Contains("已获取"),"public endpoint");
    Array.Clear(pixels);
    for(int i=0;i<600;i++){
        if(overlay.Prepare(style,462300)){
            overlay.Paint(pixels,462300);
            if(pixels.Any(x=>x>0))break;
        }
        await Task.Delay(10);
    }
    Check(pixels.Any(x=>x>0),"real video");
    int revision=overlay.Revision;
    settings.Enabled=false;
    overlay.Update(settings,url,720,true,false);
    Check(overlay.Revision!=revision&&overlay.Status==""&&!overlay.Prepare(style,462300),"reset");
    Console.WriteLine("PASS Bilibili overlay at 07:42.300 and local disable");
}
