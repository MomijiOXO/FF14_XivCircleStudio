using System;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;

namespace XivCircle;

public partial class Controller {
    BiliLookup.Episode episode;
    Task<BiliLookup.Episode> episodeTask;
    Task<string> warmTask;
    int episodeAttempts,warmRetries;
    long suggestAfter,lookupAfter;
    EpisodeSkip skip;
    bool RequestEpisode(State s){
        if(skip!=null)return true;
        if(s==null||!EpisodeSkip.ShouldLookup(s.CanAuto&&s.Auto,s.Queue.Length,s.AutoNext,
            !LivePlayback&&BiliLookup.Parse(s.Url,720,true)!=null))return false;
        if(!Allowed(AddLink)||!s.CanPlayNow){
            EpisodeNotice("切换到尚未排队的下一集需要添加链接和播放权限");
            return true;
        }
        skip=new(s.Seq,s.AutoGeneration,Now+12000);
        if(episode==null&&episodeTask==null){episodeAttempts=0;lookupAfter=0;}
        poll=0;
        return true;
    }
    void EpisodeNotice(string message){
        status=message;
        host.PrintChat("[同看] "+message);
    }
    void CheckSkip(State s){
        var request=skip;
        if(request==null)return;
        skip=null;
        if(!request.Current(s.Seq,s.Auto,Now)||!Allowed(Playback)||!Allowed(AddLink))return;
        if(request.Added!=null){
            if(request.CanPlay(s.AutoGeneration,s.Queue,s.Note))
                Enqueue("playNow",request.Added);
            else if(string.IsNullOrEmpty(s.Note)&&s.Queue.Contains(request.Added))
                Enqueue("remove",request.Added);
            return;
        }
        if(!request.CanSuggest(s.AutoGeneration,s.Queue.Length))return;
        if(todo.Count>0){skip=request;return;}
        if(!string.IsNullOrEmpty(s.AutoNext)){Enqueue("next");return;}
        if(episode==null){
            if(episodeTask!=null||episodeAttempts<2){skip=request;return;}
            EpisodeNotice("未能读取合集，已保留当前视频");
            return;
        }
        if(string.IsNullOrEmpty(episode.Url)){
            EpisodeNotice(episode.Collection==""?"该视频没有可续播的合集":"已是最后一集");
            return;
        }
        // The 0.4.6 server supports playNow only for URLs already in the queue.
        Enqueue("add",episode.Url);
        skip=request with {Added=episode.Url};
    }
    void CheckEpisode(State s,bool changed){
        if(changed||!s.Auto){
            skip=null;
            episode=null;episodeTask=null;episodeAttempts=0;suggestAfter=lookupAfter=0;
            if(changed){warmTask=null;warmRetries=0;}
        }
        if(skip!=null&&(s.Queue.Length!=0||skip.Added!=null||s.AutoGeneration!=skip.Generation||!string.IsNullOrEmpty(s.AutoNext))){
            CheckSkip(s);return;
        }
        if(!s.CanAuto||!s.Auto||LivePlayback||s.Queue.Length!=0||(skip==null&&(video?.Ready!=true||s.AutoBlocked)))return;
        if(BiliLookup.Parse(s.Url,host.Config.PreferredQuality,host.YtDlpManager.FollowSystemProxy) is not {} k)return;
        episode??=BiliLookup.Metadata(k);
        if(episodeTask?.IsCompletedSuccessfully==true){
            episode=episodeTask.Result;episodeTask=null;
        }
        if(episode==null&&episodeTask==null&&episodeAttempts<2&&Now>=lookupAfter){
            episodeAttempts++;lookupAfter=Now+6000;
            episodeTask=Task.Run(()=>BiliLookup.ReadEpisode(k));
        }
        if(skip!=null){CheckSkip(s);return;}
        if(s.Phase!="playing"||s.Length<=0||s.Pos*5<s.Length*4)return;
        if(!string.IsNullOrEmpty(s.AutoNext)){
            if(warmed==s.AutoNext&&warmTask?.IsCompletedSuccessfully==true&&warmTask.Result==null&&warmRetries<1&&Now>=warmAfter){
                warmRetries++;warmed=null;
            }
            return;
        }
        if(string.IsNullOrEmpty(episode?.Url)||Now<suggestAfter||!Allowed(Playback)||!Allowed(AddLink))return;
        suggestAfter=Now+3000;
        Enqueue("autoNext",episode.Url,s.AutoGeneration);
    }
    void DrawEpisode(State s){
        bool on=s.Auto;
        ImGui.BeginDisabled(!s.CanAuto||!Allowed(Playback)||(!on&&!Allowed(AddLink)));
        if(ImGui.Checkbox("合集自动连播",ref on))Enqueue(on?"autoOn":"autoOff");
        ImGui.EndDisabled();
        if(!s.CanAuto){ImGui.SameLine();ImGui.TextDisabled("需升级同看服务器");return;}
        if(!s.Auto||s.Url=="")return;
        if(skip!=null){ImGui.TextDisabled("正在切换到合集下一集…");return;}
        if(s.Queue.Length>0||s.AutoBlocked){ImGui.TextDisabled("本集不自动续播，手动点播优先");return;}
        if(LivePlayback||BiliLookup.Parse(s.Url,720,true)==null){ImGui.TextDisabled("仅支持 B 站合集和多 P 视频");return;}
        if(!string.IsNullOrEmpty(episode?.Collection))ImGui.TextUnformatted("当前 · "+episode.Collection);
        if(!string.IsNullOrEmpty(s.AutoNext)){
            string title=episode?.Url==s.AutoNext&&!string.IsNullOrEmpty(episode.Title)?episode.Title:s.AutoNext;
            ImGui.TextUnformatted("下一集 · "+title);
            ImGui.TextDisabled(warmed!=s.AutoNext||warmTask?.IsCompletedSuccessfully!=true?"等待预解析或正在预解析":
                warmTask.Result!=null?"已预解析，当前视频结束后播放":"预解析未成功，切换时重新解析");
        }else if(episode==null)ImGui.TextDisabled(episodeAttempts>=2&&episodeTask==null?"未能获取合集信息":"正在识别合集");
        else if(episode.Url=="")ImGui.TextDisabled(episode.Collection==""?"未识别到合集":"已是最后一集");
        else ImGui.TextDisabled("点击「下一条」可直接切集，播到 80% 自动准备下一集");
    }
}
