// XivCircle isolated video worker, AGPL-3.0. Single media lifetime per process.
using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Runtime.CompilerServices;
unsafe class Player {
 const string V="libvlc";
 const int W=960,H=540,Size=W*H*4;
 [DllImport(V)] static extern nint libvlc_new(int count,nint args);
 [DllImport(V)] static extern nint libvlc_media_new_location(nint instance,[MarshalAs(UnmanagedType.LPUTF8Str)]string url);
 [DllImport(V)] static extern void libvlc_media_add_option(nint media,[MarshalAs(UnmanagedType.LPUTF8Str)]string option);
 [DllImport(V)] static extern nint libvlc_media_player_new_from_media(nint media);
 [DllImport(V)] static extern void libvlc_video_set_callbacks(nint p,nint l,nint u,nint d,nint o);
 [DllImport(V)] static extern void libvlc_video_set_format_callbacks(nint p,nint setup,nint cleanup);
 [DllImport(V)] static extern int libvlc_media_player_play(nint p);
 [DllImport(V)] static extern void libvlc_media_player_set_pause(nint p,int pause);
 [DllImport(V)] static extern void libvlc_media_player_set_time(nint p,long t);
 [DllImport(V)] static extern long libvlc_media_player_get_time(nint p);
 [DllImport(V)] static extern long libvlc_media_player_get_length(nint p);
 [DllImport(V)] static extern int libvlc_media_player_get_state(nint p);
 [DllImport(V)] static extern int libvlc_video_get_size(nint p,uint index,out uint w,out uint h);
 [DllImport(V)] static extern int libvlc_media_player_is_seekable(nint p);
 [DllImport(V)] static extern int libvlc_audio_set_volume(nint p,int value);
 static byte* frame;
 static byte* shared;
 static int frames,formatGeneration;
 static ConcurrentQueue<string> input=new();
 // Negotiate a proportional RV32 frame within the original shared memory budget.
 // Store per-format dimensions in VLC's opaque value, including across resolution changes.
 [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
 static uint Format(nint* opaque,byte* chroma,uint* width,uint* height,uint* pitch,uint* lines){
   if(*width==0||*height==0)return 0;
   bool portrait=*width<*height;
   double scale=Math.Min((portrait?H:W)/(double)*width,(portrait?W:H)/(double)*height);
   int w=Math.Clamp((int)Math.Round(*width*scale/2)*2,2,portrait?H:W);
   int h=Math.Clamp((int)Math.Round(*height*scale/2)*2,2,portrait?W:H);
   // Codec alignment often reports 1920x1088 for a visible 1920x1080 frame.
   if(Math.Abs(w-(portrait?H:W))<=10 && Math.Abs(h-(portrait?W:H))<=10){
      w=portrait?H:W;h=portrait?W:H;
   }
   chroma[0]=(byte)'R';chroma[1]=(byte)'V';chroma[2]=(byte)'3';chroma[3]=(byte)'2';
   *width=(uint)w;*height=(uint)h;*pitch=(uint)((w*4+31)&~31);*lines=(uint)((h+31)&~31);
   *opaque=(w<<16)|h;
   Interlocked.Increment(ref formatGeneration);
   return 1;
 }
 [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
 static nint Lock(nint o,nint* planes){*planes=(nint)frame;return 0;}
 [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
 static void Display(nint o,nint id){
   int w=(int)o>>16,h=(int)o&65535;
   if(w<=0||w>W||h<=0||h>W||w*h>W*H)return;
   int row=w*4,pitch=(row+31)&~31;
   Interlocked.Increment(ref *(int*)shared);
   ((int*)shared)[1]=w;((int*)shared)[2]=h;
   if(row==pitch)Buffer.MemoryCopy(frame,shared+64,Size,row*h);
   else for(int y=0;y<h;y++)Buffer.MemoryCopy(frame+y*pitch,shared+64+y*row,row,row);
   Interlocked.Increment(ref *(int*)shared);
   Interlocked.Increment(ref frames);
 }
 // Public Bilibili videos only. Keep the temporary CDN address inside this worker.
 static string PublicBiliStream(Uri uri,int height){
    if(uri.Host is not ("www.bilibili.com" or "bilibili.com" or "m.bilibili.com"))return null;
    var id=Regex.Match(uri.AbsolutePath,@"^/video/(BV[a-zA-Z0-9]{10}|av[0-9]{1,20})(?:/|$)");
    if(!id.Success)return null;
    Console.WriteLine("stage bili");
    using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=TimeSpan.FromSeconds(7),MaxResponseContentBufferSize=4*1024*1024};
    http.DefaultRequestHeaders.Referrer=new Uri("https://www.bilibili.com/");
    http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
    JsonElement Data(string query){
        var bytes=http.GetByteArrayAsync("https://api.bilibili.com/x/"+query).GetAwaiter().GetResult();
        using var json=JsonDocument.Parse(bytes);
        var root=json.RootElement;
        if(root.GetProperty("code").GetInt32()!=0)throw new InvalidDataException();
        return root.GetProperty("data").Clone();
    }
    var video=id.Groups[1].Value;
    var query=video.StartsWith("BV")?"bvid="+video:"aid="+video[2..];
    var info=Data("web-interface/view?"+query);
    var match=Regex.Match(uri.Query,@"[?&]p=(\d+)(?:&|$)");
    int page=match.Success?int.Parse(match.Groups[1].Value):1;
    var pages=info.GetProperty("pages");
    if(page<1||page>pages.GetArrayLength())throw new InvalidDataException();
    long cid=pages[page-1].GetProperty("cid").GetInt64();
    var quality=height switch{360=>16,480=>32,_=>64};
    var data=Data("player/playurl?"+query+"&cid="+cid+"&qn="+quality+"&fnval=1&platform=html5");
    var files=data.GetProperty("durl");
    if(files.GetArrayLength()!=1)return null;
    var stream=new Uri(files[0].GetProperty("url").GetString());
    if(stream.Scheme!="https" || !stream.Host.EndsWith(".bilivideo.com",StringComparison.OrdinalIgnoreCase) ||
       !stream.IsDefaultPort || stream.UserInfo!="")return null;
    return stream.AbsoluteUri;
 }
 static string[] Resolve(string url,int height){
    var u=new Uri(url);
    if(u.Scheme!="http" && u.Scheme!="https")throw new Exception("scheme");
    if(new[]{".mp4",".m3u8",".webm",".mkv"}.Contains(Path.GetExtension(u.AbsolutePath).ToLowerInvariant()))return new[]{url};
    try{
       var direct=PublicBiliStream(u,height);
       if(direct!=null)return new[]{direct};
    }catch(Exception e) when(e is HttpRequestException or OperationCanceledException or InvalidDataException or
        JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException or FormatException or OverflowException or ArgumentException){
       // Ordinary site changes or an unavailable API can still be handled by yt-dlp.
    }
    Console.WriteLine("stage web");
    // Only the local parent can supply a resolved stream. Never forward it to the room.
    var wait=Stopwatch.StartNew();
    bool installing=false;
    while(wait.ElapsedMilliseconds<(installing?360000:90000)){
       if(!input.TryDequeue(out var line)){Thread.Sleep(20);continue;}
       if(line.StartsWith("v ")) { initialVolume=Math.Clamp(int.Parse(line[2..]),0,100);continue; }
       if(line=="installing"||line=="installed"){installing=line=="installing";wait.Restart();continue;}
       if(line.StartsWith("fail "))throw new Exception(line[5..]);
       if(!line.StartsWith("streams "))continue;
       var values=JsonSerializer.Deserialize<string[]>(line[8..]);
       if(values?.Length is not (4 or 5))throw new Exception("resolve");
       resolvedLive=values.Length==5&&values[4]=="live";
       userAgent=values[2];referer=values[3];
       return values[1]==""?new[]{values[0]}:new[]{values[0],values[1]};
    }
    throw new Exception("timeout");
 }
 static bool resolvedLive;
 static string userAgent="",referer="";
 static int initialVolume=50;
 static IwaraInput OpenIwara(string page,string[] streams,bool enabled){
    if(!enabled||streams.Length!=1||!Uri.TryCreate(page,UriKind.Absolute,out var site)||
       !(site.Host=="iwara.tv"||site.Host.EndsWith(".iwara.tv",StringComparison.OrdinalIgnoreCase))||
       !Uri.TryCreate(streams[0],UriKind.Absolute,out var media)||media.Scheme is not ("http" or "https")||
       media.AbsolutePath.EndsWith(".m3u8",StringComparison.OrdinalIgnoreCase)||
       media.AbsolutePath.EndsWith(".mpd",StringComparison.OrdinalIgnoreCase))return null;
    string proxy=MediaPlayerCore.YtDlp.MediaProxy.Resolve(streams[0],true);
    return proxy==""?null:new IwaraInput(streams[0],proxy,userAgent,referer);
 }
 static void Main(string[] args){
   try{
    Console.InputEncoding=Encoding.UTF8;
    var url=Console.ReadLine();
    Task.Run(()=>{string line;while((line=Console.ReadLine())!=null){if(line=="exit")Environment.Exit(0);input.Enqueue(line);}Environment.Exit(0);});
    bool live=url.EndsWith("#xcs-live",StringComparison.Ordinal);
    var urls=live?new[]{url[..^9]}:Resolve(url,int.TryParse(args[2],out var height)?height:720);
    live|=resolvedLive;
    if(live&&new Uri(urls[0]).Scheme is not ("http" or "https"))throw new Exception("scheme");
    Console.WriteLine("stage buffer");
    using var map=MemoryMappedFile.OpenExisting(args[0]);
    using var view=map.CreateViewAccessor();
    byte* basePtr=null;view.SafeMemoryMappedViewHandle.AcquirePointer(ref basePtr);shared=basePtr;
    frame=(byte*)NativeMemory.AlignedAlloc(Size+W*4*32,64);
    var dll=NativeLibrary.Load(Path.Combine(args[1],"libvlc.dll"));
    NativeLibrary.SetDllImportResolver(typeof(Player).Assembly,(name,asm,path)=>name==V?dll:0);
    using var iwara=OpenIwara(url,urls,args.Length>3 && args[3]=="system");
    if(iwara!=null){urls[0]=iwara.LocalUrl;referer="";userAgent="";}
    var inst=libvlc_new(0,0);if(inst==0)throw new Exception("vlc");
    var m=libvlc_media_new_location(inst,urls[0]);if(m==0)throw new Exception("media");
    void Opt(string a)=>libvlc_media_add_option(m,":"+a);
    if(live){Opt("network-caching=3000");Opt("live-caching=3000");Opt("clock-jitter=0");}
    else Opt("network-caching=1500");
    Opt("no-video-title-show");Opt("avcodec-hw=none");
    if(userAgent!="")Opt("http-user-agent="+userAgent);
    else Opt("http-user-agent=Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
    if(referer!="")Opt("http-referrer="+referer);
    else if(url.Contains("bilibili.com")||url.Contains("b23.tv"))Opt("http-referrer=https://www.bilibili.com/");
    if(urls.Length>1)Opt("input-slave="+urls[1]);
    var p=libvlc_media_player_new_from_media(m);if(p==0)throw new Exception("player");
    libvlc_video_set_callbacks(p,(nint)(delegate* unmanaged[Cdecl]<nint,nint*,nint>)&Lock,0,(nint)(delegate* unmanaged[Cdecl]<nint,nint,void>)&Display,0);
    libvlc_video_set_format_callbacks(p,(nint)(delegate* unmanaged[Cdecl]<nint*,byte*,uint*,uint*,uint*,uint*,uint>)&Format,0);
    libvlc_audio_set_volume(p,0);
    if(libvlc_media_player_play(p)!=0)throw new Exception("start");
    bool hold=false,ready=false,running=false;int vol=initialVolume;
    var time=Stopwatch.StartNew();long last=-500;
    int measuredGeneration=-1;
    long lastFrameAt=0;
    int lastFrame=0;
    while(true){
      int st=libvlc_media_player_get_state(p);
      if(st==7)throw new Exception("decode");
      if(st==6){if(live)throw new Exception("live-ended");if(!ready)throw new Exception("decode");Console.WriteLine("end");Thread.Sleep(Timeout.Infinite);}
      if(!hold && Volatile.Read(ref frames)>0 && st==3){if(live)ready=true;else libvlc_media_player_set_pause(p,1);hold=true;}
      if(hold && !ready && st==4)ready=true;
      if(!ready && time.ElapsedMilliseconds>30000)throw new Exception("buffer");
      while(input.TryDequeue(out var line)){
        var a=line.Split(' ');
        if(a[0]=="v"){vol=Math.Clamp(int.Parse(a[1]),0,100);if(running)libvlc_audio_set_volume(p,vol);}
        if(!ready)continue;
        if(!live && a[0]=="seek" && libvlc_media_player_is_seekable(p)!=0)libvlc_media_player_set_time(p,long.Parse(a[1]));
        if(a[0]=="play" && !running){if(!live)libvlc_media_player_set_pause(p,0);libvlc_audio_set_volume(p,vol);running=true;}
        if(a[0]=="pause" && running){if(live)libvlc_audio_set_volume(p,0);else libvlc_media_player_set_pause(p,1);running=false;}
      }
      if(time.ElapsedMilliseconds-last>=200){
        last=time.ElapsedMilliseconds;
        int count=Volatile.Read(ref frames);
        if(count!=lastFrame||!running){lastFrame=count;lastFrameAt=last;}
        else if(live&&ready&&last-lastFrameAt>=12000)throw new Exception("live-ended");
        int generation=Volatile.Read(ref formatGeneration);
        if(generation!=measuredGeneration && generation>0 && libvlc_video_get_size(p,0,out uint vw,out uint vh)==0 && vw is >0 and <=32767 && vh is >0 and <=32767){
           Volatile.Write(ref ((int*)shared)[3],(int)((vw<<16)|vh));
           measuredGeneration=generation;
        }
        Console.WriteLine($"{(ready?"ready":"load")} {libvlc_media_player_get_time(p)} {(live?0:libvlc_media_player_get_length(p))} {st}");
      }
      Thread.Sleep(12);
    }
   }catch(Exception ex){Console.WriteLine("error "+(ex.GetType()==typeof(Exception)?ex.Message:ex.GetType().Name));Environment.Exit(1);}
 }
}
