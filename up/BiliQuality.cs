using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace XivCircle;
internal record BiliStream(string Video,string Audio,int Quality){
    internal static string Label(int id)=>id switch{16=>"360P",32=>"480P",64=>"720P",74=>"720P60",80=>"1080P",112=>"1080P 高码率",116=>"1080P60",_=>"未知"};
    static string Link(JsonElement stream){
        static string Allow(string raw){
            if(!Uri.TryCreate(raw,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo!="")return null;
            if(uri.Host.EndsWith(".bilivideo.com",StringComparison.OrdinalIgnoreCase)&&uri.IsDefaultPort)return uri.AbsoluteUri;
            return uri.Host.EndsWith(".bilivideo.cn",StringComparison.OrdinalIgnoreCase)?uri.AbsoluteUri:null;
        }
        string best=null;
        if(stream.TryGetProperty("baseUrl",out var link)||stream.TryGetProperty("base_url",out link))
            best=Allow(link.GetString());
        if((stream.TryGetProperty("backupUrl",out var backups)||stream.TryGetProperty("backup_url",out backups))&&backups.ValueKind==JsonValueKind.Array){
            foreach(var raw in backups.EnumerateArray()){
                var safe=Allow(raw.GetString());
                if(safe==null)continue;
                if(new Uri(safe).IsDefaultPort&&(best==null||!new Uri(best).IsDefaultPort))return safe;
                best??=safe;
            }
        }
        return best;
    }
    internal static BiliStream Choose(JsonElement dash,int height,bool high,bool lower){
        int rank(int id)=>id switch{16=>360,32=>480,64 or 74=>720,80 or 112 or 116=>1080,_=>0};
        var audio=dash.GetProperty("audio").EnumerateArray().OrderByDescending(x=>x.GetProperty("bandwidth").GetInt32()).Select(Link).FirstOrDefault(x=>x!=null);
        if(audio==null)return null;
        var streams=dash.GetProperty("video").EnumerateArray()
            .Select(x=>new{Id=x.GetProperty("id").GetInt32(),Rate=x.GetProperty("bandwidth").GetInt32(),
                Avc=x.GetProperty("codecs").GetString().StartsWith("avc"),Url=Link(x)})
            .Where(x=>x.Url!=null&&rank(x.Id)>0&&(rank(x.Id)==height||lower&&rank(x.Id)<height))
            .OrderByDescending(x=>rank(x.Id)).ThenByDescending(x=>x.Avc)
            .ThenByDescending(x=>high?x.Rate:x.Id is 80 or 64?1:0);
        var s=streams.FirstOrDefault();
        return s==null?null:new(s.Url,audio,s.Id);
    }
    internal static async Task<BiliStream> Fetch(BiliLookup.Key key,string session,int height,bool high,bool lower){
        try{
            using var timeout=new CancellationTokenSource(6500);
            var ct=timeout.Token;
            var info=await BiliLookup.Info(key,ct).ConfigureAwait(false);
            long cid=info.GetProperty("pages")[key.Page-1].GetProperty("cid").GetInt64();
            using var client=BiliAccount.Client(key.SystemProxy);
            var url=$"https://api.bilibili.com/x/player/playurl?{BiliLookup.Query(key)}&cid={cid}&qn={(height==1080?high?116:80:key.Quality)}&fnval=16&fnver=0";
            var data=await BiliAccount.Get(client,url,ct,session).ConfigureAwait(false);
            return Choose(data.GetProperty("dash"),height,high,lower);
        }catch(Exception){return null;}
    }
}
