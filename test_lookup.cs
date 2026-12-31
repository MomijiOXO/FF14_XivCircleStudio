using System;
using System.Threading;
using System.Threading.Tasks;
using XivCircle;
static void Check(bool ok){if(!ok)throw new Exception("lookup regression");}
const string url="https://www.bilibili.com/video/BV14dxQemEZA";
var key=BiliLookup.Parse(url,720,true).Value;
Check(key==BiliLookup.Parse(url+"/?spm_id_from=333&p=1",720,true));
Check(key!=BiliLookup.Parse(url+"?p=2",720,true));
Check(key!=BiliLookup.Parse(url,480,true));
Check(key!=BiliLookup.Parse(url,720,false));
foreach(var bad in new[]{url+"?p=0",url+"#xcs-live","https://live.bilibili.com/14047",url.Replace(".com/",".com.example/"),"file:///video/av1"})
    Check(BiliLookup.Parse(bad,720,true)==null);
using(var doc=System.Text.Json.JsonDocument.Parse("""
{"bvid":"BV1fvUKzpEMZ","pages":[{},{"part":"P2"}],"ugc_season":{"title":"Season","sections":[{"episodes":[{"bvid":"BV1fvUKzpEMZ"},{"bvid":"BV1ZSkrzMEQ4","title":"Next"}]}]}}
""")){
    Check(BiliLookup.Describe(doc.RootElement,1).Url.EndsWith("/?p=2"));
    Check(BiliLookup.Describe(doc.RootElement,2).Url.EndsWith("/BV1ZSkrzMEQ4/"));
}
using(var doc=System.Text.Json.JsonDocument.Parse("""
{"bvid":"BV1fvUKzpEMZ","pages":[{}],"ugc_season":{"title":"Season","sections":[{"episodes":[{"bvid":"BV1fvUKzpEMZ"}]}]}}
"""))Check(BiliLookup.Describe(doc.RootElement,1).Url=="");
if(args.Length>0&&args[0]=="season"){
    var current=BiliLookup.Parse("https://www.bilibili.com/video/BV1fvUKzpEMZ/",720,true).Value;
    var episode=await BiliLookup.ReadEpisode(current);
    Console.WriteLine(episode);
    Check(episode?.Url=="https://www.bilibili.com/video/BV1ZSkrzMEQ4/");
    var next=BiliLookup.Parse(episode.Url,720,true).Value;
    var result=await BiliLookup.Shared.Get(next,true,out _);
    Console.WriteLine(result==null?"fallback":"PASS next episode stream resolved");
    return;
}
if(args.Length>0){
    var watch=System.Diagnostics.Stopwatch.StartNew();
    var stream=await BiliLookup.Shared.Get(key,false,out _);
    Console.WriteLine($"public lookup {watch.ElapsedMilliseconds}ms {(stream==null?"fallback":"success")}");
    if(stream!=null){
        watch.Restart();
        Check(await BiliLookup.Shared.Get(key,false,out var source)==stream&&source=="cache");
        Console.WriteLine($"repeat {watch.Elapsed.TotalMilliseconds:F2}ms");
    }
    return;
}
long now=0;
int calls=0;
var gate=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
var cache=new BiliLookup(async (k,ct)=>{Interlocked.Increment(ref calls);return await gate.Task.WaitAsync(ct);},()=>now);
var warm=cache.Get(key,true,out _);
var play=cache.Get(key,false,out var kind);
Check(kind=="shared"&&warm==play);
gate.SetResult("a");
Check(await play=="a");
Check(await cache.Get(key,false,out kind)=="a"&&kind=="cache"&&calls==1);
now=120001;
await cache.Get(key,false,out kind);
Check(calls==2&&kind=="network");
cache.Forget(key);
await cache.Get(key,false,out kind);
Check(calls==3);
var failures=new BiliLookup((k,ct)=>throw new System.Net.Http.HttpRequestException(),()=>now);
Check(await failures.Get(key,false,out _)==null);
Console.WriteLine("PASS page, quality, proxy, scope, shared warm-up, cache, TTL, eviction and failure");
