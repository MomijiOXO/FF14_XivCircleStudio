using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace XivCircle;

// Only public single-file Bilibili VOD. Never cache cookies, SABR sessions or live URLs.
internal sealed class BiliLookup {
    internal readonly record struct Key(string Id,int Page,int Quality,bool SystemProxy);
    internal static Key? Parse(string url,int height,bool proxy){
        if(!Uri.TryCreate(url,UriKind.Absolute,out var u) || u.Scheme is not ("http" or "https")
            || !u.IsDefaultPort || u.UserInfo!="" || u.Host is not ("www.bilibili.com" or "bilibili.com" or "m.bilibili.com")
            || url.EndsWith("#xcs-live",StringComparison.Ordinal))return null;
        var id=Regex.Match(u.AbsolutePath,@"^/video/(BV[a-zA-Z0-9]{10}|av[0-9]{1,20})(?:/|$)");
        if(!id.Success)return null;
        var page=Regex.Match(u.Query,@"[?&]p=([^&]*)");
        int n=1;
        if(page.Success&&(!int.TryParse(page.Groups[1].Value,out n)||n<1))return null;
        return new(id.Groups[1].Value,n,height switch{360=>16,480=>32,_=>64},proxy);
    }
    internal static readonly BiliLookup Shared=new(Fetch,()=>Environment.TickCount64);
    readonly Func<Key,CancellationToken,Task<string>> fetch;
    readonly Func<long> now;
    readonly Dictionary<Key,(Task<string> Work,long Until)> entries=new();
    readonly SemaphoreSlim slots=new(3,3);
    readonly SemaphoreSlim background=new(1,1);
    internal BiliLookup(Func<Key,CancellationToken,Task<string>> fetch,Func<long> now){
        this.fetch=fetch;this.now=now;
    }
    internal void Forget(Key key){lock(entries)entries.Remove(key);}
    internal Task<string> Get(Key key,bool warm,out string source){
        lock(entries){
            long t=now();
            foreach(var k in entries.Where(e=>e.Value.Until<=t).Select(e=>e.Key).ToArray())entries.Remove(k);
            if(entries.TryGetValue(key,out var item)){
                source=item.Work.IsCompleted?"cache":"shared";
                return item.Work;
            }
            source="network";
            if(warm&&!background.Wait(0))return Task.FromResult<string>(null);
            if(entries.Count>=24)entries.Remove(entries.MinBy(e=>e.Value.Until).Key);
            var work=Task.Run(async ()=>{
                try{
                    using var limit=new CancellationTokenSource(3500);
                    await slots.WaitAsync(limit.Token).ConfigureAwait(false);
                    try{return await fetch(key,limit.Token).ConfigureAwait(false);}
                    finally{slots.Release();}
                }catch(Exception){return null;}
                finally{if(warm)background.Release();}
            });
            entries[key]=(work,t+120000);
            _=work.ContinueWith(done=>{
                if(done.Result!=null)return;
                lock(entries)if(entries.TryGetValue(key,out var current)&&current.Work==done)entries.Remove(key);
            },CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
            return work;
        }
    }
    static HttpClient Client(bool proxy){
        var http=new HttpClient(new SocketsHttpHandler{UseProxy=proxy,UseCookies=false,AllowAutoRedirect=false,
            PooledConnectionLifetime=TimeSpan.FromMinutes(2)}){MaxResponseContentBufferSize=4*1024*1024};
        http.DefaultRequestHeaders.Referrer=new Uri("https://www.bilibili.com/");
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        return http;
    }
    static readonly Lazy<HttpClient> direct=new(()=>Client(false)),system=new(()=>Client(true));
    internal record Episode(string Collection,string Url,string Title){
        internal string CurrentTitle {get;init;}
    }
    internal static string PageTitle(JsonElement info,int page){
        if(!info.TryGetProperty("title",out var name))return null;
        var title=name.GetString();
        if(info.TryGetProperty("pages",out var pages)&&pages.GetArrayLength()>1&&page>0&&page<=pages.GetArrayLength()){
            string part=pages[page-1].TryGetProperty("part",out var v)?v.GetString():null;
            return $"{title} · P{page}"+(string.IsNullOrWhiteSpace(part)||part==title?"":" "+part);
        }
        return title;
    }
    static readonly Dictionary<Key,Episode> episodes=new();
    internal static Episode Describe(JsonElement info,int page){
        string Text(JsonElement e,string prop)=>e.TryGetProperty(prop,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():"";
        bool Valid(string id)=>Regex.IsMatch(id,@"^BV[A-Za-z0-9]{10}$");
        string id=Text(info,"bvid");
        if(!Valid(id)||!info.TryGetProperty("pages",out var pages)||page<1||page>pages.GetArrayLength())return null;
        string Label(string prefix,int index,int total)=>$"{prefix}（{index}/{total}）";
        if(page<pages.GetArrayLength())
            return new(Label("多P视频",page,pages.GetArrayLength()),$"https://www.bilibili.com/video/{id}/?p={page+1}",Text(pages[page],"part"));
        if(info.TryGetProperty("ugc_season",out var season)&&season.ValueKind==JsonValueKind.Object&&season.TryGetProperty("sections",out var sections)){
            foreach(var section in sections.EnumerateArray()){
                if(!section.TryGetProperty("episodes",out var list))continue;
                int n=list.GetArrayLength();
                for(int i=0;i<n;i++){
                    if(Text(list[i],"bvid")!=id)continue;
                    string label=Label(Text(season,"title"),i+1,n);
                    if(i+1==n)return new(label,"","");
                    var next=list[i+1];
                    string bv=Text(next,"bvid");
                    if(!Valid(bv)||bv==id)return new(label,"","");
                    return new(label,$"https://www.bilibili.com/video/{bv}/",Text(next,"title"));
                }
            }
        }
        return new(page>1?Label("多P视频",page,page):"","","");
    }
    internal static Episode Metadata(Key key){
        lock(episodes)return episodes.GetValueOrDefault(key);
    }
    static async Task<JsonElement> Data(Key key,string query,CancellationToken token){
        var http=(key.SystemProxy?system:direct).Value;
        using var response=await http.GetAsync("https://api.bilibili.com/x/"+query,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if(doc.RootElement.GetProperty("code").GetInt32()!=0)return default;
        return doc.RootElement.GetProperty("data").Clone();
    }
    internal static string Query(Key key)=>key.Id.StartsWith("BV")?"bvid="+key.Id:"aid="+key.Id[2..];
    internal static async Task<JsonElement> Info(Key key,CancellationToken token){
        var info=await Data(key,"web-interface/view?"+Query(key),token).ConfigureAwait(false);
        try{
            var episode=Describe(info,key.Page);
            if(episode!=null)lock(episodes){
                if(episodes.Count>=64)episodes.Remove(episodes.Keys.First());
                episodes[key]=episode with {CurrentTitle=PageTitle(info,key.Page)};
            }
        }catch(InvalidOperationException){} // Optional collection metadata must not break playback.
        return info;
    }
    internal static async Task<byte[]> Comments(Key key,CancellationToken token){
        var info=await Info(key,token).ConfigureAwait(false);
        long cid=info.GetProperty("pages")[key.Page-1].GetProperty("cid").GetInt64();
        if(cid<=0)throw new System.IO.InvalidDataException();
        var client=(key.SystemProxy?system:direct).Value;
        using var response=await client.GetAsync($"https://comment.bilibili.com/{cid}.xml",token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
    }
    internal static async Task<Episode> ReadEpisode(Key key){
        try{
            using var limit=new CancellationTokenSource(3500);
            await Info(key,limit.Token).ConfigureAwait(false);
            return Metadata(key);
        }catch(Exception){return null;}
    }
    static async Task<string> Fetch(Key key,CancellationToken token){
        var query=Query(key);
        var info=await Info(key,token).ConfigureAwait(false);
        if(!info.TryGetProperty("pages",out var pages)||key.Page>pages.GetArrayLength())return null;
        long cid=pages[key.Page-1].GetProperty("cid").GetInt64();
        var data=await Data(key,$"player/playurl?{query}&cid={cid}&qn={key.Quality}&fnval=1&platform=html5",token).ConfigureAwait(false);
        if(!data.TryGetProperty("durl",out var files)||files.GetArrayLength()!=1)return null;
        var stream=new Uri(files[0].GetProperty("url").GetString());
        if(stream.Scheme!="https"||!stream.Host.EndsWith(".bilivideo.com",StringComparison.OrdinalIgnoreCase)
            || !stream.IsDefaultPort || stream.UserInfo!="")return null;
        return stream.AbsoluteUri;
    }
}
