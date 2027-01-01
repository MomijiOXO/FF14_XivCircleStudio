using System;
using System.Threading.Tasks;
using System.Text.Json;
using XivCircle;
static void Check(bool condition){if(!condition)throw new Exception("Title regression");}
using var doc=JsonDocument.Parse("""{"title":"锻刀","pages":[{"part":"开场"},{"part":"决赛"}]}""");
Check(BiliLookup.PageTitle(doc.RootElement,2)=="锻刀 · P2 决赛");
Check(VideoTitles.Clean("  进度 100%\n第二行 ")=="进度 100% 第二行");
Check(VideoTitles.Fallback("https://example.com/short%20film.mp4?token=secret")=="short film.mp4");
Check(!VideoTitles.Supported(new Uri("https://youtube.com.invalid/watch")));
var labels=new VideoTitles();
string a="https://youtu.be/one",b="https://youtu.be/two";
int calls=0;
Task<string> Read(string u){calls++;return Task.FromResult("同名视频");}
void Tick()=>labels.Tick(a,new[]{a,b},720,true,Read,(u,t)=>{});
Tick();
for(int i=0;i<6&&labels.Display(b)!="同名视频";i++){await Task.Delay(375);Tick();}
Check(calls==2&&labels.Display(a)=="同名视频"&&labels.Display(b)=="同名视频");
Console.WriteLine("PASS duplicate names, caching, multipart, safe fallback");
if(args.Length>0){
    const string current="https://www.bilibili.com/video/BV1fvUKzpEMZ/";
    const string next="https://www.bilibili.com/video/BV1ZSkrzMEQ4/";
    for(int i=0;i<15;i++){
        labels.Tick(current,new[]{next},720,true,Read,(u,t)=>Console.WriteLine(t));
        if(labels.Known(current)!=null&&labels.Known(next)!=null)break;
        await Task.Delay(380);
    }
    Check(labels.Display(current).Contains("巴西")&&labels.Display(next).Contains("五枚合")&&calls==2);
    Console.WriteLine("PASS current and queued Bili title");
}
