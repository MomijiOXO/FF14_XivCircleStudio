using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace XivCircle;

// All cache mutations happen on the UI thread. Workers only return plain text.
internal sealed partial class VideoTitles {
    sealed record Entry(string Text,long Until);
    readonly Dictionary<string,Entry> cache=new();
    readonly Dictionary<string,Task<string>> pending=new();
    long nextCheck;
    internal static string Clean(string text){
        if(string.IsNullOrWhiteSpace(text))return null;
        string value=string.Join(" ",text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
        if(value==""||value=="NA"||value.StartsWith("http://",StringComparison.OrdinalIgnoreCase)
            ||value.StartsWith("https://",StringComparison.OrdinalIgnoreCase))return null;
        if(value.Length<=240)return value;
        return value[..(char.IsHighSurrogate(value[239])?239:240)]+"…";
    }
    internal static bool Supported(Uri u){
        if(u.Scheme is not ("http" or "https")||!u.IsDefaultPort||u.UserInfo!="")return false;
        return u.Host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "youtu.be"
          or "www.iwara.tv" or "iwara.tv" or "b23.tv" or "live.bilibili.com"
          or "www.twitch.tv" or "twitch.tv" or "vimeo.com" or "www.vimeo.com";
    }
    internal static string Fallback(string url){
        if(!Uri.TryCreate(url,UriKind.Absolute,out var u))return "未知视频";
        var filename=Uri.UnescapeDataString(u.AbsolutePath.TrimEnd('/').Split('/').Last());
        return Clean(filename)??u.Host;
    }
    internal static string HistoryLabel(string url,string saved)=>Clean(saved)??Fallback(url);
    internal string Known(string url,string saved=null){
        if(cache.TryGetValue(url,out var entry)&&entry.Text!=null)return entry.Text;
        return Clean(saved);
    }
    internal string Display(string url,string saved=null){
        if(string.IsNullOrEmpty(url))return "";
        return Known(url,saved)??(cache.ContainsKey(url)?Fallback(url):"正在获取标题…");
    }
    internal bool Tick(string current,IEnumerable<string> queue,int quality,bool proxy,Func<string,Task<string>> resolve,
                       Action<string,string> remember){
        long now=Environment.TickCount64;
        if(now<nextCheck)return false;
        nextCheck=now+350;
        bool changed=false;
        void Store(string url,string text){
            if(cache.Count>=256&&!cache.ContainsKey(url))cache.Remove(cache.Keys.First());
            text=Clean(text);
            cache[url]=new(text,now+(text==null?120000:1800000));
            if(text!=null)remember(url,text);
            changed=true;
        }
        foreach(var pair in pending.Where(x=>x.Value.IsCompleted).ToArray()){
            pending.Remove(pair.Key);
            Store(pair.Key,pair.Value.IsCompletedSuccessfully?pair.Value.Result:null);
        }
        void Schedule(string url){
            if(string.IsNullOrWhiteSpace(url)||pending.ContainsKey(url))return;
            if(cache.TryGetValue(url,out var hit)&&hit.Until>now)return;
            if(BiliLookup.Parse(url,quality,proxy) is {} key){
                var info=BiliLookup.Metadata(key);
                if(info?.CurrentTitle!=null){Store(url,info.CurrentTitle);return;}
                if(pending.Count>=2)return;
                pending[url]=Task.Run(async ()=>{
                    // Give the player or next-episode warm-up a chance to populate the cache.
                    await Task.Delay(500).ConfigureAwait(false);
                    var episode=BiliLookup.Metadata(key)??await BiliLookup.ReadEpisode(key).ConfigureAwait(false);
                    return episode?.CurrentTitle;
                });
            }else if(Uri.TryCreate(url,UriKind.Absolute,out var page)&&Supported(page)){
                if(pending.Count==0)pending[url]=Task.Run(()=>resolve(page.AbsoluteUri));
            }else Store(url,null);
        }
        Schedule(current);
        foreach(string item in queue)Schedule(item);
        return changed;
    }
}
