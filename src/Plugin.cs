using XivMediaPlayer.Windows;
﻿// XivCircle Studio 0.3, 2026-12-29, AGPL-3.0. Placement, room keys and projection
// adapted from Sebane1/XivMediaPlayer Plugin.cs and WorldVideoRenderer.cs.
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using MediaPlayerCore.YtDlp;
using System.Numerics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Game.Command;
using Dalamud.Configuration;
using Screen=XivMediaPlayer.Networking.Models.TvPlacement;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using MediaPlayerCore.Compositing;
[assembly:System.Reflection.AssemblyVersion("0.4.8.10")]
namespace XivCircle;
[Serializable] public class Settings:IPluginConfiguration {
 public Dictionary<string,GroupProfile> Profiles {get;set;}=new();
 public int Version{get;set;}=1;
 public string Server{get;set;}="";
 public string ResumeMode{get;set;}="circle"; // Legacy profiles only stored Server.
 public int Volume{get;set;}=45;
 public ScreenSound Sound{get;set;}=new();
 public DanmakuOptions Danmaku {get;set;}=new();
 public bool CorrectDrift=true;
 public int BiliHeight=1080,RenderHeight=720;
 public bool BiliFallback=true,BiliHigh=true;
}
public record State(int Seq,string Phase,string Url,string[] Queue,int Members,int Ready,int Delay,int Wait,long Pos,long Length,string Note,Screen[] Screens,int Rights=0,bool CanPlayNow=false,bool CanAuto=false,bool Auto=false,string AutoNext="",bool AutoBlocked=false,long AutoGeneration=0,bool CanEarly=false,bool CanSocket=false,bool CanAudience=false);
record ActionItem(string Cmd,string Url,long Pos,int Seq,string Event,Screen Screen=null);
record Result(State State,long Sent,long Received);
sealed class Video:IDisposable {
 public const int W=960,H=540;
 readonly byte[] buf;
 readonly int maxWidth;
 readonly Task<BiliStream> dash;
 readonly bool strict;
 internal volatile string SourceQuality="解析中";
 internal int ActualWidth,ActualHeight;
 readonly MemoryMappedFile map;
 readonly MemoryMappedViewAccessor view;
 readonly Process proc;
 public volatile bool Ready,End,Live,Interrupted;
 internal static bool BiliRoom(Uri page){
    if(page.Host!="live.bilibili.com")return false;
    var path=page.AbsolutePath.Trim('/');
    if(path.StartsWith("blanc/",StringComparison.Ordinal))path=path[6..];
    return path.Length>0 && path.All(char.IsAsciiDigit);
 }
 public volatile string Error="",Stage="正在解析视频链接";
 public long Length,Time;
 public int VisibleWidth,VisibleHeight;
 public int PlayState;
 int last;
 public bool Playing;
 public bool JoinedTimeline;
 public int FrameSequence=>view.ReadInt32(0);
 readonly object sendLock=new();
 volatile bool disposed;
 // Resolve web pages through the same manager (quality, headers, YouTube helper)
 // used in classic playback. Keep mutable yt-dlp headers serialized. Public Bili lookups run independently.
 static readonly SemaphoreSlim resolutionGate=new(1,1);
 readonly Stopwatch elapsed=Stopwatch.StartNew();
 readonly Task<string> direct;
 readonly BiliLookup.Key? lookup;
 readonly string source;
 readonly Action<string> log;
 long bufferAt,readyAt;
 bool logged;
 volatile bool usedDirect;
 public volatile bool RefreshStream;
 public void LogStart(){
    if(logged)return;
    logged=true;
    log?.Invoke($"同步等待 {elapsed.ElapsedMilliseconds-readyAt}ms，合计 {elapsed.ElapsedMilliseconds}ms");
 }
 async Task ResolvePage(YtDlpManager manager,string url){
    bool entered=false;
    try{
       if(disposed)return;
       Task<string> plain=direct;
       string origin=source;
       if(dash!=null){
           Stage="正在获取 B 站可用画质";
           var stream=await dash.ConfigureAwait(false);
           if(disposed)return;
           if(!strict&&stream?.Quality is 16 or 32&&lookup?.Quality==64)stream=null;
           if(stream!=null){
               usedDirect=!strict;
               SourceQuality=BiliStream.Label(stream.Quality);
               Send("streams "+JsonSerializer.Serialize(new[]{stream.Video,stream.Audio,"","https://www.bilibili.com/","vod"}));
               return;
           }
           if(strict){Send("fail quality");return;}
       }
       if(dash!=null&&!strict&&lookup is {} key)plain=BiliLookup.Shared.Get(key,false,out origin);
       if(plain!=null){
          Stage="正在解析哔哩哔哩视频";
          var stream=await plain.ConfigureAwait(false);
          if(disposed)return;
          log?.Invoke($"B站 {origin} {(stream==null?"fallback":"ok")}，启动至解析完成 {elapsed.ElapsedMilliseconds}ms");
          if(stream!=null){
              SourceQuality="普通直链";usedDirect=true;
              Send("streams "+JsonSerializer.Serialize(new[]{stream,"","","https://www.bilibili.com/","vod"}));
              return;
          }
          Stage="正在使用备用解析";
       }
       if(!manager.IsAvailable()){
          Stage="正在准备 yt-dlp，等待下载完成";
          Send("installing");
          if(!await manager.EnsureBinaryAsync().ConfigureAwait(false)){Send("fail missing");return;}
          if(disposed)return;
          Send("installed");
          Stage="正在解析网页视频";
       }
       var queued=elapsed.ElapsedMilliseconds;
       await resolutionGate.WaitAsync().ConfigureAwait(false);
       entered=true;
       var begin=elapsed.ElapsedMilliseconds;
       log?.Invoke($"yt-dlp 排队 {begin-queued}ms");
       if(disposed)return;
       if(!Uri.TryCreate(url,UriKind.Absolute,out var page)||page.Scheme is not ("http" or "https") ||
          !string.IsNullOrEmpty(page.UserInfo)||url.Any(char.IsControl)){Send("fail resolve");return;}
       var normalized=page.AbsoluteUri;
       string reason="resolve";
       void Notice(object sender,Exception e){
          string m=e.Message.ToLowerInvariant();
          if(m.Contains("ssl_connect")||m.Contains("curl: (35)")||m.Contains("sslerror"))reason="tls";
          else if(m.Contains("timed out")||m.Contains("timeout"))reason="timeout";
          else if(m.Contains("403")||m.Contains("forbidden"))reason="denied";
          else if(m.Contains("sign in")||m.Contains("login required"))reason="login";
       }
       string[] streams=null;
       manager.OnError+=Notice;
       try{
          streams=await manager.ResolveStreamUrl(normalized).ConfigureAwait(false);
          if(!disposed&&(streams==null||streams.Length==0)&&reason is "tls" or "timeout"){
             Stage="网络连接失败，正在重试一次";
             await Task.Delay(900).ConfigureAwait(false);
             if(disposed)return;
             streams=await manager.ResolveStreamUrl(normalized).ConfigureAwait(false);
          }
       }finally{manager.OnError-=Notice;log?.Invoke($"yt-dlp 解析 {elapsed.ElapsedMilliseconds-begin}ms，结果 {(streams?.Length>0?"ok":reason)}");}
       if(disposed)return;
       if(streams==null||streams.Length==0){Send("fail "+reason);return;}
       SourceQuality="yt-dlp";
       var first=streams[0];
       if(YtDlpManager.IsSabrLocalFile(first) && Path.IsPathFullyQualified(first)){
          var path=manager.ResolveSabrPlayPathForVlc(first);
          if(path==null || !Path.GetFullPath(path).StartsWith(Path.GetFullPath(Path.GetTempPath()),StringComparison.OrdinalIgnoreCase))
             {Send("fail resolve");return;}
          first=new Uri(path).AbsoluteUri;
       }else if(!WebStream(first)){Send("fail resolve");return;}
       Live=manager.LastLivePage==normalized||BiliRoom(page);
       var audio=!Live && streams.Length>1 && WebStream(streams[1]) ? streams[1] : "";
       var headers=YtDlpManager.MergeStreamHeaders(null,manager.LastResolvedHttpHeaders,normalized);
       string Header(string name)=>headers.TryGetValue(name,out var value) && !string.IsNullOrEmpty(value)
           && value.Length<=4096 && !value.Any(char.IsControl)?value:"";
       var referer=Header("Referer");
       if(referer==""&&BiliRoom(page))referer="https://live.bilibili.com/";
       Send("streams "+JsonSerializer.Serialize(new[]{first,audio,Header("User-Agent"),referer,Live?"live":"vod"}));
    }catch(Exception){if(!disposed)Send("fail resolve");}
    finally{if(entered)resolutionGate.Release();}
 }
 static bool WebStream(string value)=>Uri.TryCreate(value,UriKind.Absolute,out var u) &&
     u.Scheme is "http" or "https" && u.UserInfo=="" && !value.Any(char.IsControl);
 public Video(string path,string dependencies,string url,int vol,YtDlpManager manager,int quality)
    :this(path,dependencies,url,vol,manager,quality,false,null){}
 internal Video(string path,string dependencies,string url,int vol,YtDlpManager manager,int quality,bool fallback,Action<string> logger,Settings prefs=null,string session=null){
    int render=prefs?.RenderHeight is 720 or 1080?prefs.RenderHeight:540;
    maxWidth=render*16/9;buf=new byte[maxWidth*render*4];
    log=logger;
    lookup=BiliLookup.Parse(url,quality,manager?.FollowSystemProxy==true);
    if(!fallback&&lookup is {} key){
        strict=prefs?.BiliFallback==false;
        if(prefs!=null&&(session!=null||strict)){
            int desired=prefs.BiliHeight is 360 or 480 or 720?prefs.BiliHeight:1080;
            dash=BiliStream.Fetch(key,session,desired,prefs.BiliHigh,!strict);
        }
        if(!strict&&dash==null)direct=BiliLookup.Shared.Get(key,false,out source);
    }
    Live=url.EndsWith("#xcs-live",StringComparison.Ordinal)||(Uri.TryCreate(url,UriKind.Absolute,out var page)&&BiliRoom(page));
    var helper=Path.Combine(path,"worker","CirclePlayer.dll");
    var lib=Path.Combine(dependencies,"libvlc","win-x64");
    if(!File.Exists(Path.Combine(lib,"libvlc.dll"))||!File.Exists(helper))throw new Exception("缺少播放器，请检查依赖");
    var id="circle"+Guid.NewGuid().ToString("N");
    var pi=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe")){
       WorkingDirectory=lib,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
       StandardInputEncoding=new UTF8Encoding(false)};
    foreach(var x in new[]{helper,id,lib,quality.ToString(),manager?.FollowSystemProxy==true?"system":"default",render.ToString()})pi.ArgumentList.Add(x);
    map=MemoryMappedFile.CreateNew(id,2*buf.Length+64);view=map.CreateViewAccessor();
    proc=new Process{StartInfo=pi,EnableRaisingEvents=true};
    proc.OutputDataReceived+=(_,e)=>{
       if(e.Data==null)return;
       var x=e.Data.Split(' ');
       if(x[0]=="end"){End=true;return;}
       if(x[0]=="stage" && x.Length==2){
          Stage=x[1] switch{"bili"=>"正在解析哔哩哔哩视频","buffer"=>"正在缓冲视频首帧",_=>"正在解析网页视频"};
          if(x[1]=="buffer")bufferAt=elapsed.ElapsedMilliseconds;
          if(x[1]=="web")_ = Task.Run(()=>ResolvePage(manager,url));
          return;
       }
       if(x[0]=="error"){
          if(usedDirect && lookup is {} bad && e.Data is ("error decode" or "error buffer")){
              BiliLookup.Shared.Forget(bad);
              RefreshStream=true;
          }
          if(!Live&&!fallback&&!strict&&e.Data=="error stalled")RefreshStream=true;
          Interrupted=Live && e.Data is "error live-ended" or "error decode" or "error buffer" or "error tls" or "error timeout";
          Error=e.Data switch{
            "error live-ended"=>"直播已结束或连接中断",
            "error quality"=>"无法获取所选画质，请检查登录或开启自动降级",
            "error missing"=>"yt-dlp 下载失败，请在播放器设置 → 来源重试",
            "error certificate"=>"证书验证失败，请检查网络",
            "error login"=>"该视频需要登录",
            "error stalled"=>"播放进度停滞，请尝试本机重同步",
            "error decode"=>"视频流无法播放",
            "error buffer"=>"首帧缓冲超时",
            "error tls"=>"HTTPS 连接中断，请检查系统代理和站点分流",
            "error denied"=>"网站拒绝访问（403）",
            "error timeout"=>"解析超时，请检查网络和代理",
            "error resolve"=>"网页解析失败",
            _=>"播放器启动失败"};
          Ready=false;return;
       }
       if(x.Length==4&&long.TryParse(x[1],out var a)&&long.TryParse(x[2],out var b)&&int.TryParse(x[3],out var st)){
         if(!Ready&&x[0]=="ready"){
             readyAt=elapsed.ElapsedMilliseconds;
             log?.Invoke($"首帧缓冲 {readyAt-bufferAt}ms，本机就绪 {readyAt}ms");
         }
         Time=a;Length=Live?0:b;PlayState=st; Ready=x[0]=="ready";
       }
    };
    proc.Exited+=(_,_)=>{Ready=false;if(!End&&Error=="")Error="播放器已退出";};
    try{proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();Send(url);Send("v "+vol);}
    catch{Dispose();throw;}
 }
 public void Send(string x){
    lock(sendLock){if(disposed)return;try{proc.StandardInput.WriteLine(x);}catch{Error="播放器通信中断";}}
 }
 int overlayRevision;
 long overlayTime=-1;
 readonly FrameUpload upload=new();
 public IDalamudTextureWrap Frame(ITextureProvider provider,DanOverlay overlay,DanmakuOptions options,long time,IDalamudTextureWrap previous){

    int n=view.ReadInt32(0);
    if(n==0||(n&1)!=0)return null;
    int slot=((n>>1)-1)&1;
    int w=view.ReadInt32(16+slot*8),h=view.ReadInt32(20+slot*8);
    if(w<1||w>maxWidth||h<1||h>maxWidth||w*h>buf.Length/4)return null;
    ActualWidth=w;ActualHeight=h;
    bool paint=options.Enabled&&overlay.Prepare(options.Style(w,h),time);
    if(n==last&&overlayRevision==overlay.Revision&&(!paint||overlayTime==time))return null;
    int size=view.ReadInt32(12);
    int vw=size>>16,vh=size&65535;
    if(vw>0&&vh>0&&(SourceQuality=="普通直链"||SourceQuality=="yt-dlp"))SourceQuality=$"{vw} × {vh}";
    // VLC's visible dimensions exclude codec padding. Prefer the output orientation after rotation.
    if(vw>0 && vh>0 && Math.Abs((double)vw*h/(vh*w)-1)<0.05){
        VisibleWidth=vw;VisibleHeight=vh;
    }else{VisibleWidth=w;VisibleHeight=h;}
    int bytes=w*h*4;
    view.ReadArray(64+slot*buf.Length,buf,0,bytes);
    Thread.MemoryBarrier();
    if(view.ReadInt32(32+slot*4)!=n)return null;
    last=n;
    overlayRevision=overlay.Revision;overlayTime=time;
    if(paint)overlay.Paint(buf,time);
    return upload.Write(provider,previous,buf,w,h);
 }
 public void Dispose(){
    disposed=true;
    try{if(!proc.HasExited)proc.Kill(true);}catch{}
    upload.Dispose();proc.Dispose();view.Dispose();map.Dispose();
 }
}
public partial class Controller:IDisposable {
 readonly IDalamudPluginInterface pi; readonly ICommandManager commands; readonly IClientState client;
 readonly IObjectTable objects; readonly IGameGui gui; readonly ITextureProvider textures;
 readonly bool ownsCommand;
 internal bool SimpleDisplay;
 readonly Settings cfg; readonly XivMediaPlayer.Plugin host;
 readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(5),MaxResponseContentBufferSize=1024*1024};
 readonly string peer=Guid.NewGuid().ToString("N");
 readonly Queue<ActionItem> todo=new();
 static long Now=>Environment.TickCount64;
 string address,root="",key="",status="",error="",editId="",loadError="";
 bool open=false,reported,manual,dragging;
 long poll,received,sample,lastSeek,startAt;
 FrameClock frameClock;
 int volume;
 Video video;
 State state;
 IDalamudTextureWrap frame;
 Task<Result> pending;
 CircleSocket channel=new();
 bool lastWatching,lastFailed;
 long checkAudience;
 bool Watching(State snapshot){
    if(!secondary&&host.FloatOpen)return true;
    if(snapshot?.Screens is not {Length:>0} screens||objects.LocalPlayer is not {} me)return false;
    var here=me.Position;
    float radius=lastWatching?53:50;
    return screens.Any(tv=>Vector3.DistanceSquared(here,new Vector3(tv.PositionX,tv.PositionY,tv.PositionZ))<=radius*radius);
 }
 long SyncInterval(State s){
    if(skip!=null)return 300;
    if(!channel.Online)return s.Phase=="loading"||s.Delay>0?350:850;
    if(s.Phase=="loading")return Math.Clamp(s.Wait*1000L,500,3000);
    if(s.Delay>0)return s.Delay+50;
    if(s.Phase!="playing"||s.Length<=0)return 15000;
    long threshold=s.Length*4/5;
    long next=s.Auto&&s.Pos<threshold?threshold:s.Length;
    return Math.Clamp(next-s.Pos+50,350,15000);
 }
 Vector3 pos,rot;
 float width=4;
 public Controller(IDalamudPluginInterface pi,ICommandManager commands,IClientState client,IObjectTable objects,IGameGui gui,ITextureProvider textures,XivMediaPlayer.Plugin parent){
    this.pi=pi;this.commands=commands;this.client=client;this.objects=objects;this.gui=gui;this.textures=textures;
    host=parent;account=new BiliAccount(pi.ConfigDirectory.FullName,host.Config.FollowSystemProxy);cfg=host.Config.Circle??=new Settings();address=ServerEndpoint.Display(cfg.Server);cfg.Sound??=new();volume=cfg.Volume;
    cfg.ResumeMode="circle";
    root=host.Config.ServerUrl;
    if(root==ServerEndpoint.Default)cfg.Server="";
    InitGroups();
    ownsCommand=commands.AddHandler("/circle",new CommandInfo((_,args)=>{
        var action=args.Trim();
        if(action.Length==0)open=!open;
        else if(action.Equals("settings",StringComparison.OrdinalIgnoreCase))host.ToggleConfigUi();
        else host.StudioMenu(action);
    }){HelpMessage="打开或隐藏同看控制台"});
    pi.UiBuilder.Draw+=Draw;pi.UiBuilder.OpenMainUi+=Show;
 }
 internal bool Connected=>root!="";
 internal long Position=>Target();
 bool LivePlayback=>video?.Live==true||Url.EndsWith("#xcs-live",StringComparison.Ordinal);
 internal long Length=>LivePlayback?0:state?.Length??0;
 internal bool Playing=>video?.Playing==true;
 internal bool Paused=>state?.Phase=="paused";
 readonly SeekFields seekFields=new();
 int seekGeneration;
 internal int PlaybackGeneration=>seekGeneration;
 internal bool CanPlayQueued=>state?.CanPlayNow==true;
 internal bool CanSeekTime=>Allowed(Playback)&&Length>0&&state?.Phase is ("playing" or "paused")&&!Url.EndsWith("#xcs-live",StringComparison.Ordinal);
 internal string Url=>state?.Url??"";
 internal string Title=>host.DisplayTitle(Url);
 // Render the entire tightly packed texture using its source display aspect.
 internal int FrameWidth=>video?.VisibleWidth>0?video.VisibleWidth:frame?.Width??Video.W;
 internal int FrameHeight=>video?.VisibleHeight>0?video.VisibleHeight:frame?.Height??Video.H;
 internal int Volume=>volume;
 internal IntPtr Texture {get{
    if(frame==null)return IntPtr.Zero;
    var h=frame.Handle;
    return Unsafe.As<ImTextureID,IntPtr>(ref h);
 }}
 internal string Failure=>loadError!=""?loadError:video?.Error??"";
 internal string ScreenStatus {
    get {
       if(error!="" && (state==null||Now-received>5000))return "同步失败，请检查连接";
       if(liveRecovery.Pending)return "直播连接中断，正在本机重连";
       if(Failure!="")return Failure+"，点刷新重试";
       if(Url!=""){
          if(video?.Ready!=true)return video?.Stage??"正在准备播放器";
          if(state.Phase=="loading")return $"等待成员就绪 {state.Ready}/{state.Members}";
          if(state.Phase=="playing" && startAt>Now)return $"即将播放 {1+(startAt-Now)/1000} 秒";
       }
       return "";
    }
 }
 internal void Control(string cmd,string url="")=>Enqueue(cmd,url);
 internal void Toggle()=>Enqueue(Paused?"resume":"pause");
 internal void Seek(long t){if(!LivePlayback)Enqueue("seek","",t);}
 internal void Reload()=>Load(Url);
 int oldVolume=45;
 internal void Mute(){if(volume>0){oldVolume=volume;SetVolume(0);}else SetVolume(oldVolume);}
 internal void SetVolume(int value){cfg.Volume=Math.Clamp(value,0,100);ApplyOutput(cfg.Volume);}
 internal void ApplyOutput(int value){
    if(volume==value)return;
    volume=value;video?.Send("v "+volume);
 }
 internal void Show()=>open=true;
 void Reset(){
    frameClock=default;dan.Reset();video?.Dispose();video=null;frame?.Dispose();frame=null;loadError="";reported=false;manual=false;lastSeek=Now;
 }
 void Change(string next){
    channel.Dispose();channel=new();lastWatching=lastFailed=false;checkAudience=0;
    ClearViews();
    if(key!=""&&root!="")_ = Leave(root,key);
    skip=null;episode=null;episodeTask=null;key=next;state=null;todo.Clear();pending=null;editId="";poll=0;received=0;error="";status="";Reset();
 }
 async Task Leave(string server,string room){
    try{using var r=await SendRoom(Secret,server+"/api/rooms/"+ScopePath+Uri.EscapeDataString(room)+"/circle",new{peer,cmd="leave",@event=Guid.NewGuid().ToString("N")}).ConfigureAwait(false);}catch{}
 }
 void Enqueue(string cmd,string url="",long position=0,Screen screen=null){
    int need=cmd switch{"add"=>AddLink,"save"=>CreateScreen|MoveScreen|Resize,"delete"=>DeleteScreen,"ended"=>0,_=>Playback};
    if(need!=0&&!Allowed(need)){status="没有此操作的权限，请联系房主";host.PrintErrorChat("[同看] "+status);return;}
    if(todo.Count>=32||key=="")return;
    if(cmd=="next"&&RequestEpisode(state))return;
    if(cmd is "stop" or "autoOff" or "clear" or "playNow" or "retry" or "add")skip=null;
    todo.Enqueue(new(cmd,url,position,state?.Seq??0,Guid.NewGuid().ToString("N"),screen));poll=0;
 }
 static bool Link(string value)=>value!=null && value.Length<=4096&&!value.Any(char.IsControl)&&Uri.TryCreate(value,UriKind.Absolute,out var u)&&u.Scheme is "http" or "https"&&u.UserInfo=="";
 async Task<HttpResponseMessage> SendRoom(string token,string url,object data){
    using var req=new HttpRequestMessage(data==null?HttpMethod.Delete:HttpMethod.Post,url);
    if(data!=null)req.Content=JsonContent.Create(data);
    if(token!="")req.Headers.Add("X-Circle-Key",token);
    return await http.SendAsync(req).ConfigureAwait(false);
 }
 async Task<Result> Fetch(CircleSocket link,string token,string route,ActionItem a,int seq,bool ready,long length,bool watching,bool failed){
    if(a?.Screen!=null){
        using var resp=a.Cmd=="delete"?await SendRoom(token,route+"/tvs/"+Uri.EscapeDataString(a.Screen.Id),null).ConfigureAwait(false):
          await SendRoom(token,route+"/tvs",a.Screen).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
    }
    long sent=Now;
    var payload=new{peer,seq=a?.Seq??seq,ready=ready&&(a==null||seq==a.Seq),length,watching,failed,
      cmd=a?.Screen!=null?"":a?.Cmd??"",url=a?.Url??"",pos=a?.Pos??0,@event=a?.Event??""};
    var pushed=await link.Request<State>(payload).ConfigureAwait(false);
    if(pushed?.Screens!=null&&pushed.Queue!=null&&pushed.Url!=null)return new(pushed,sent,Now);
    if(link.Cancelled)throw new OperationCanceledException();
    sent=Now;
    using var response=await SendRoom(token,route+"/circle",payload).ConfigureAwait(false);
    response.EnsureSuccessStatusCode();
    var value=await response.Content.ReadFromJsonAsync<State>().ConfigureAwait(false);
    if(value?.Screens==null||value.Queue==null||value.Url==null)throw new InvalidDataException();
    return new(value,sent,Now);
 }
 readonly LiveRecovery liveRecovery=new();
 string warmed;
 bool warmedNearEnd,notifiedReady;
 long warmAfter;
 void WarmNext(State s){
    if(video?.Ready!=true||s.Phase!="playing"||video.Live||Now<warmAfter)return;
    string next=s.Queue.FirstOrDefault()??s.AutoNext;
    if(string.IsNullOrEmpty(next))return;
    bool near=s.Length>0&&s.Length-s.Pos<=45000;
    if(next==warmed&&(!near||warmedNearEnd))return;
    warmed=next;warmedNearEnd=near;warmAfter=Now+5000;
    if(Link(next)&&BiliLookup.Parse(next,cfg.BiliHeight,host.YtDlpManager.FollowSystemProxy) is {} k)
        warmTask=BiliLookup.Shared.Get(k,true,out _);
 }
 void Load(string url,bool reconnect=false,bool fallback=false){
    warmed=null;warmedNearEnd=false;notifiedReady=false;
    if(!reconnect)liveRecovery.Reset();
    else liveRecovery.Stalled(Now,0,false);
    Reset();
    if(string.IsNullOrEmpty(url))return;
    if(!Link(url)){loadError="链接格式错误";return;}
    int quality=BiliLookup.Parse(url,720,false)!=null?cfg.BiliHeight:host.Config.PreferredQuality;
    try{video=new Video(pi.AssemblyLocation.DirectoryName,host.PlaybackDirectory,url,volume,host.YtDlpManager,quality,fallback,msg=>host.PluginLog.Information("[同看耗时] "+msg),cfg,account?.Session);}catch(Exception e){loadError=e.Message;}
 }
 long Target()=>state==null?0:state.Pos+(state.Phase=="playing"?Math.Max(0,Now-startAt):0);
 void Tick(){
    if(root==""||!host.RuntimeReady||!client.IsLoggedIn){if(key!="")Change("");return;}
    if(!secondary)GroupTick();
    if(Private&&Active==null)return;
    var loc=host.LocationKey??"";if(loc.StartsWith("zone_")&&!host.Config.EnableOutdoorPublicScreens)loc="";if(loc!=key){Change(loc);refreshAt=0;}
    if(!secondary)DirectoryTick();
    if(key=="")return;
    if(all)TickViews();
    if(pending?.IsCompleted==true){
       var finished=pending;pending=null;
       try{
         var res=finished.GetAwaiter().GetResult();var s=res.State;
         if(Private)rights=s.Rights;
         received=res.Received;sample=(res.Sent+received)/2;error="";
         if(s.Note!="")status=s.Note;
         bool changed=state?.Seq!=s.Seq||state?.Url!=s.Url;
         if(changed){seekFields.Reset(s.Pos);seekGeneration++;dragging=false;}
         if(secondary)foreach(var tv in s.Screens)tv.Id=scope+"."+tv.Id;
         if((s.CanAudience&&!Watching(s))||((all||secondary)&&s.Screens.Length==0)){
             if(video!=null||loadError!="")Reset();
         }
         else if(changed||video==null&&loadError==""&&s.Url!="")Load(s.Url);
         else if(state!=null && state.Phase!="loading" && received-sample<500 &&
           Math.Abs(Target()-s.Pos)>1100 && s.Phase!="idle")manual=true;
         if(s.Phase=="playing")startAt=sample+s.Delay;
         state=s;CheckEpisode(s,changed);WarmNext(s);if(!secondary)host.SyncCircleInfo(s.Url,s.Queue,Target(),changed,s.Phase=="playing" && s.Delay<=0);
         poll=Now+(todo.Count>0?0:SyncInterval(s));
         checkAudience=0;
       }catch(HttpRequestException e) when(Private&&e.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized){
          if(secondary){Change("");denied=true;return;}
          rights=0;refreshAt=0;groups=Array.Empty<WatchGroup>();Change("");host.PrepareCircle();
          groupNote="小组权限已变化，正在重新确认";return;
       }catch(Exception e){skip=null;error="同步失败 · "+e.Message;poll=Now+1800;}
    }
    if(video?.RefreshStream==true&&state!=null){
       host.PluginLog.Information("[同看耗时] 播放中断，本机重新解析一次");
       Load(state.Url,fallback:true);
    }
    if(pending==null&&video?.Ready==true&&!notifiedReady&&state?.Phase=="loading"){
       notifiedReady=true;poll=0;
    }
    if(pending==null){
       if(state?.CanSocket==true&&!channel.Online&&Now>=poll)
           channel.Start(root+"/api/rooms/"+ScopePath+Uri.EscapeDataString(key),Secret);
       if(channel.Changed()||todo.Count>0)poll=0;
       if(Now>=checkAudience){
           checkAudience=Now+250;
           bool watching=Watching(state),failed=loadError!=""||video?.Error is {Length:>0};
           if(watching!=lastWatching||failed!=lastFailed){
               lastWatching=watching;lastFailed=failed;poll=0;
           }
       }
    }
    if(pending==null&&Now>=poll){
       todo.TryDequeue(out var action);
       pending=Fetch(channel,Secret,root+"/api/rooms/"+ScopePath+Uri.EscapeDataString(key),action,state?.Seq??0,video?.Ready==true,Math.Max(0,video?.Length??0),lastWatching,lastFailed);
    }
    if(video==null||state==null)return;
    if(state.CanAudience&&!lastWatching){Reset();return;}
    if(video.Live){
        if(!video.Interrupted&&liveRecovery.Stalled(Now,video.FrameSequence,video.Playing&&state.Phase=="playing")){
            video.Interrupted=true;video.Ready=false;video.Error="直播画面长时间无响应";
        }
        if(video.Interrupted||video.End){
            if(liveRecovery.Retry(Now,true))Load(Url,reconnect:true);
            return;
        }
        if(video.Ready)liveRecovery.Retry(Now,false);
    }else if(video.End&&!reported){reported=true;Enqueue("ended");return;}
    if(!video.Ready||video.End)return;
    bool run=state.Phase=="playing"&&Now>=startAt&&Now-received<(state.CanSocket?23000:8000);
    long target=Target();
    // Only seek this decoder. A later viewer must never send a room-wide seek or retry.
    bool joining=!video.Live&&!video.JoinedTimeline && (run || (state.Phase=="paused"&&Now-received<(state.CanSocket?23000:8000)));
    if(joining){
        video.JoinedTimeline=true;
        if(FrameClock.NeedsSeek(target,video.Time))video.Send("seek "+target);
        manual=false;lastSeek=Now;
    }
    if(run!=video.Playing){
        if(!joining && run && video.Length>0 && FrameClock.NeedsSeek(target,video.Time)){video.Send("seek "+target);manual=false;}
        if(run)video.LogStart();
        video.Send(run?"play":"pause");video.Playing=run;lastSeek=Now;
    }
    if(video.Length>0 && (manual || (cfg.CorrectDrift&&(video.PlayState==3||state.Phase=="paused")&&Now-lastSeek>10000&&Math.Abs(target-video.Time)>3500&&Now-received<4000))){
       video.Send("seek "+target);lastSeek=Now;manual=false;
    }
    if(!run&&video.Live)return;
    long stamp=Stopwatch.GetTimestamp();
    if(frameClock.Due(stamp)){
        var options=cfg.Danmaku??=new();
        dan.Update(options,Url,host.Config.PreferredQuality,host.YtDlpManager.FollowSystemProxy,LivePlayback);
        long displayTime=options.Enabled?dan.Clock(target,video.Time,run,(long)(stamp*(1000.0/Stopwatch.Frequency))):target;
        var next=video.Frame(textures,dan,options,displayTime,frame);
        if(next!=null){
            frameClock.Present(stamp);
            if(!ReferenceEquals(frame,next)){frame?.Dispose();frame=next;}
        }
    }
 }
 void Render(Screen tv){
    var tr=new WorldScreenTransform{Position=new(tv.PositionX,tv.PositionY,tv.PositionZ),RotationDegrees=new(tv.RotationX,tv.RotationY,tv.RotationZ),Scale=new(tv.ScaleX,tv.ScaleY)};
    var (a,b,c,d)=tr.Corners;
    if(!gui.WorldToScreen(a,out var A)||!gui.WorldToScreen(b,out var B)||!gui.WorldToScreen(c,out var C)||!gui.WorldToScreen(d,out var D))return;
    var draw=ImGui.GetBackgroundDrawList();
    if(frame!=null){
        var fit=VideoFit.Scale(tv.ScaleX/tv.ScaleY,(float)FrameWidth/FrameHeight);
        if(fit!=Vector2.One){
            draw.AddQuadFilled(A,B,C,D,0xff000000);
            VideoFit.Inset(ref A,ref B,ref C,ref D,fit);
        }
        draw.AddImageQuad(frame.Handle,A,B,C,D,new(0,0),new(1,0),new(1,1),new(0,1),0xffffffff);
    }
    else draw.AddQuadFilled(A,B,C,D,0xff241c18);
 }
 void Draw(){
    try{account.Tick();Tick();if(state!=null&&(!host.NativeScene||(SimpleDisplay&&!host.EditingPlacement))){
        foreach(var tv in state.Screens)Render(tv);
        foreach(var view in views.Values)if(view.state!=null)foreach(var tv in view.state.Screens)view.Render(tv);
    }}catch(Exception ex){error=ex.Message;}
    if(groupOpen)DrawGroups();
    if(!open)return;
    ImGui.SetNextWindowSize(new Vector2(530,650),ImGuiCond.FirstUseEver);
    bool visible=ImGui.Begin("XivCircle Studio  ·  同看###circle",ref open);
    try{if(visible)Panel();}finally{ImGui.End();}
 }
 string liveUrl="",liveNote="";
 void LocalPlay(string command){
    Change("");root="";host.PrepareCircle();cfg.ResumeMode="off";InitGroups();host.UseServer("",true);error="";
    host.StudioMenu(command);host.ShowVideo();
 }
 static readonly bool ShowLiveControls=false;
 void Streams(){
    if(!ImGui.CollapsingHeader("直播"))return;
    ImGui.TextWrapped("这里只填观看端的拉流地址。OBS 推流地址和密钥留在 OBS，切勿分享。");
    ImGui.InputTextWithHint("##live","直播拉流地址，如 https://…/live.m3u8",ref liveUrl,4096);
    string url=liveUrl.Trim();
    bool valid=Uri.TryCreate(url,UriKind.Absolute,out var u)&&u.Host!=""&&u.UserInfo==""&&!url.Any(char.IsWhiteSpace)&&!url.Any(char.IsControl);
    if(Connected){
        ImGui.TextWrapped("当前分类的所有观众都能获取完整链接。请只分享可公开给他们的 HTTP(S) 直播直链。");
        ImGui.BeginDisabled(!Allowed(AddLink)||key==""||state==null);
        if(ImGui.Button(Private?"加入小组播放列表":"加入公开播放列表")){
            if(!valid||!Link(url)||u.Fragment!=""||url.Length>4087)liveNote="请输入不含 # 的 HTTP(S) 拉流直链，RTMP 仅支持本地观看。";
            else if(todo.Count>=32)liveNote="提交队列已满，请稍后再试。";
            else{Enqueue("add",url+"#xcs-live");liveNote="已提交直播，按播放列表顺序播放。";liveUrl="";}
        }
        ImGui.EndDisabled();
        if(!Allowed(AddLink))ImGui.TextDisabled("分享直播需要房主授予添加链接权限");
    }
    ImGui.TextWrapped("本地播放支持网页和 HTTP(S)、RTMP(S) 拉流，会断开同看。");
    if(ImGui.Button("仅本地播放")){
       if(valid&&u.Scheme is "http" or "https" or "rtmp" or "rtmps"){
          liveNote="";LocalPlay((u.Scheme.StartsWith("rtmp")?"rtmp ":"play ")+url);
       }else liveNote="请填写 HTTP(S) 或 RTMP(S) 观看地址";
    }
    if(liveNote!="")ImGui.TextUnformatted(liveNote);
    if(!Connected && host.Config.ServerUrl=="" && ImGui.Button("停止本地播放"))host.Stop();
 }
 void Panel(){
    if(ImGui.Button("播放器设置"))host.ToggleConfigUi();
    ImGui.SameLine();if(ImGui.Button("屏幕设置"))host.StudioMenu("screen");
    ImGui.SameLine();if(ImGui.Button("小组")){groupOpen=!groupOpen;if(groupOpen)refreshAt=0;}
    ImGui.SameLine();if(ImGui.Button("浮窗"))host.StudioMenu("video");
    if(host.FloatOpen){
        bool locked=host.Config.FloatLocked;
        if(ImGui.Checkbox("锁定浮窗并穿透鼠标",ref locked)){host.Config.FloatLocked=locked;host.Config.Save();}
        ImGui.SameLine();if(ImGui.Button("重置位置和大小"))host.ResetFloat();
        if(!locked)ImGui.TextDisabled("拖动画面移动，拖动右下角缩放。再次点击「浮窗」关闭。");
    }
    if(!host.RuntimeReady){ImGui.TextWrapped("正在下载XivMediaplayer依赖，请等待下载完成。如有报错，请在下载窗口重试。");return;}
    if(ShowLiveControls&&!all)Streams();
    ImGui.Separator();
    if(!Connected)ImGui.TextWrapped("请在播放器设置 → 高级 → 服务器同步中检查服务器地址。");
    else if(key=="")ImGui.TextUnformatted("等待进入游戏");
    if(Connected)DrawWatching();
    if(error!="")ImGui.TextWrapped(ServerEndpoint.HideDefault(error).Replace("%","%%"));
    if(state==null||all)return;
    var s=state;
    string label=s.Phase switch{"loading"=>"等待就绪 · "+Math.Max(0,s.Wait-(Now-received)/1000)+" 秒","paused"=>"已暂停","playing"=>startAt>Now?$"{(startAt-Now)/1000.0:F1} 秒后开播":"播放中",_=>"等待点播"};
    ImGui.TextUnformatted($"{label}    就绪 {s.Ready}/{s.Members}");
    if(s.Url!="")ImGui.TextUnformatted(LivePlayback?"当前 · 直播（各端缓冲可能不同）":"当前 · "+Title);
    if(status!="")ImGui.TextUnformatted(status);
    if(ScreenStatus!="")ImGui.TextUnformatted(ScreenStatus);
    DrawPlaybackButtons(s);
    ImGui.BeginDisabled(!Allowed(Playback));
    if(Length>0){
        int seek=dragging?seekValue:(int)(Target()/1000);
        float gap=ImGui.GetStyle().ItemSpacing.X;
        float reserve=SeekFields.Width+gap;
        float timeWidth=ImGui.CalcTextSize(SeekTime.Progress(s.Length,s.Length)).X+2*ImGui.GetStyle().FramePadding.X;
        bool inline=ImGui.GetContentRegionAvail().X>=reserve+timeWidth+2*ImGui.GetFrameHeight()+3*gap;
        FineTune.Integer("##progress",ref seek,0,(int)(s.Length/1000),out bool seekDone,out dragging,inline?reserve:0,showTime:true);
        seekValue=seek;
        if(seekDone)Enqueue("seek","",seekValue*1000L);
        if(inline)ImGui.SameLine();
        ImGui.PushID(seekGeneration);
        ImGui.BeginDisabled(!CanSeekTime);
        seekFields.Draw(s.Length,Seek);
        ImGui.EndDisabled();
        ImGui.PopID();
    }
    ImGui.EndDisabled();
    if(!cfg.Sound.Unified&&host.HasAudioScreens){
        ImGui.TextUnformatted($"本机音量 {volume}% · 请在各屏幕底部调节");
    }else{
        int setting=cfg.Volume;
        if(FineTune.Integer("本机音量",ref setting,0,100,out bool saveVolume,out _))SetVolume(setting);
        if(saveVolume)host.Config.Save();
    }
    if(Connected && host.NativeScene) ImGui.Checkbox("简易显示（世界屏幕画面异常时使用）",ref SimpleDisplay);
    if(ImGui.Checkbox("自动校准进度",ref cfg.CorrectDrift))host.Config.Save();
    if(video!=null)ImGui.TextUnformatted($"本机 {SeekTime.Format(video.Time)}    同步往返约 {2*(received-sample)} ms");
    ImGui.Separator();
    bool expanded=ImGui.TreeNodeEx($"待播列表 ({s.Queue.Length})###list",ImGuiTreeNodeFlags.DefaultOpen|ImGuiTreeNodeFlags.NoTreePushOnOpen);
    if(ImGui.GetContentRegionAvail().X>ImGui.CalcTextSize("待播列表 (100)    合集自动连播").X+65)ImGui.SameLine();
    DrawEpisode(s);
    if(expanded){
        if(!s.CanPlayNow&&s.Queue.Length>0)ImGui.TextDisabled("服务器升级后可使用立即播放");
        ImGui.BeginDisabled(!Allowed(Playback));
        int i=0;foreach(var u in s.Queue){
          ImGui.PushID(u);
          ImGui.BeginDisabled(!s.CanPlayNow);
          if(ImGui.SmallButton("立即播放"))Enqueue("playNow",u);
          ImGui.EndDisabled();
          ImGui.SameLine();
          if(ImGui.SmallButton("移除"))Enqueue("remove",u);
          ImGui.PopID();
          ImGui.SameLine();VideoTitles.DrawLabel($"{++i}. {host.DisplayTitle(u)}");
        }
        if(ImGui.Button("清空待播"))Enqueue("clear");
        ImGui.SameLine();if(ImGui.Button("停止并清空"))Enqueue("stop");
        ImGui.EndDisabled();
    }
    ImGui.Separator();
    if(!host.NativeScene && ImGui.CollapsingHeader("世界屏幕",ImGuiTreeNodeFlags.DefaultOpen)){
        if(Allowed(CreateScreen)&&ImGui.Button("在角色前方新建")){
           var me=objects.LocalPlayer;if(me!=null){
             var dir=new Vector3(MathF.Sin(me.Rotation),0,MathF.Cos(me.Rotation));
             var tr=new WorldScreenTransform();tr.PlaceLookingAt(me.Position+dir*5+Vector3.UnitY*2,me.Position+Vector3.UnitY*2);
             pos=tr.Position;rot=tr.RotationDegrees;editId=Guid.NewGuid().ToString();SaveScreen();
           }
        }
        int i=0;
        foreach(var tv in s.Screens){
           ImGui.PushID(i);
           ++i;if(Allowed(MoveScreen|Resize)&&ImGui.SmallButton("编辑屏幕 "+i)){editId=tv.Id;pos=new(tv.PositionX,tv.PositionY,tv.PositionZ);rot=new(tv.RotationX,tv.RotationY,tv.RotationZ);width=tv.ScaleX;}
           ImGui.SameLine();if(Allowed(DeleteScreen)&&ImGui.SmallButton("删除")){Enqueue("delete","",0,tv);editId="";}
           ImGui.PopID();
        }
        if(editId!=""){
           bool done=false;
           ImGui.BeginDisabled(!Allowed(MoveScreen));
           FineTune.Number("位置 X",ref pos.X,0.03f,-1000,1000,"%.2f",0.01f,ref done);
           FineTune.Number("位置 Y",ref pos.Y,0.03f,-1000,1000,"%.2f",0.01f,ref done);
           FineTune.Number("位置 Z",ref pos.Z,0.03f,-1000,1000,"%.2f",0.01f,ref done);
           FineTune.Number("俯仰",ref rot.X,0,-90,90,"%.1f°",1,ref done);
           FineTune.AnglePresets("pitch",ref rot.X);
           FineTune.Number("水平",ref rot.Y,0,-180,180,"%.1f°",1,ref done);
           FineTune.AnglePresets("yaw",ref rot.Y);
           FineTune.Number("翻滚",ref rot.Z,0,-180,180,"%.1f°",1,ref done);
           ImGui.EndDisabled();
           ImGui.BeginDisabled(!Allowed(Resize));
           FineTune.Number("宽度",ref width,0,0.5f,24,"%.2f",0.05f,ref done);
           ImGui.EndDisabled();
           if(ImGui.Button("保存屏幕"))SaveScreen();
        }
    }
 }
 int seekValue;
 internal void Submit(string input){
    if(!Allowed(AddLink)){host.PrintErrorChat("[同看] 房主未授予添加链接权限");return;}
    input=BiliLink.Complete(input);
    if(!Link(input)){status="请使用网页视频或直链";host.PrintErrorChat("[同看] "+status);return;}
    if(key==""||todo.Count>=32){status="暂时无法提交，请稍后重试";host.PrintErrorChat("[同看] "+status);return;}
    if(input==Url && Failure!=""){Reload();status="正在本机重试";return;}
    Enqueue("add",input);status="已提交";
    host.PrintChat(Url==""?"[同看] 已提交，正在等待服务器响应。":"[同看] 已提交到播放列表。");
 }
 void SaveScreen()=>Enqueue("save","",0,new Screen{Id=editId,PositionX=pos.X,PositionY=pos.Y,PositionZ=pos.Z,ScaleX=width,ScaleY=width*9/16,RotationX=rot.X,RotationY=rot.Y,RotationZ=rot.Z});
 public void Dispose(){
    pi.UiBuilder.Draw-=Draw;pi.UiBuilder.OpenMainUi-=Show;if(ownsCommand)commands.RemoveHandler("/circle");
    account?.Dispose();Change("");http.Dispose();
 }
}
