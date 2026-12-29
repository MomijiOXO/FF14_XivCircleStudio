// XivCircle isolated video worker, AGPL-3.0. Single media lifetime per process.
using System;
using System.IO;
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
 [DllImport(V)] static extern void libvlc_video_set_format(nint p,string format,uint w,uint h,uint pitch);
 [DllImport(V)] static extern int libvlc_media_player_play(nint p);
 [DllImport(V)] static extern void libvlc_media_player_set_pause(nint p,int pause);
 [DllImport(V)] static extern void libvlc_media_player_set_time(nint p,long t);
 [DllImport(V)] static extern long libvlc_media_player_get_time(nint p);
 [DllImport(V)] static extern long libvlc_media_player_get_length(nint p);
 [DllImport(V)] static extern int libvlc_media_player_get_state(nint p);
 [DllImport(V)] static extern int libvlc_media_player_is_seekable(nint p);
 [DllImport(V)] static extern int libvlc_audio_set_volume(nint p,int value);
 static byte* frame;
 static byte* shared;
 static int frames;
 static ConcurrentQueue<string> input=new();
 [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
 static nint Lock(nint o,nint* planes){*planes=(nint)frame;return 0;}
 [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
 static void Display(nint o,nint id){
   Interlocked.Increment(ref *(int*)shared);
   Buffer.MemoryCopy(frame,shared+64,Size,Size);
   Interlocked.Increment(ref *(int*)shared);
   Interlocked.Increment(ref frames);
 }
 static string[] Resolve(string url,string yt){
    var u=new Uri(url);
    if(u.Scheme!="http" && u.Scheme!="https")throw new Exception("scheme");
    if(new[]{".mp4",".m3u8",".webm",".mkv"}.Contains(Path.GetExtension(u.AbsolutePath).ToLowerInvariant()))return new[]{url};
    var pi=new ProcessStartInfo(yt){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
    foreach(var a in new[]{"--ignore-config","--no-playlist","--no-cache-dir","--socket-timeout","8","--retries","1","-f","best[height<=720]/bestvideo[height<=720][vcodec^=avc]+bestaudio/bestvideo[height<=720]+bestaudio/best","-g","--",url})pi.ArgumentList.Add(a);
    using var proc=Process.Start(pi);
    var stdout=proc.StandardOutput.ReadToEndAsync();
    proc.StandardError.ReadToEndAsync();
    if(!proc.WaitForExit(40000)){proc.Kill(true);throw new Exception("timeout");}
    var urls=stdout.Result.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    if(proc.ExitCode!=0||urls.Length==0||urls.Any(x=>!Uri.TryCreate(x,UriKind.Absolute,out var a)||a.Scheme is not ("http" or "https")))throw new Exception("resolve");
    return urls;
 }
 static void Main(string[] args){
   try{
    Console.InputEncoding=Encoding.UTF8;
    var url=Console.ReadLine();
    Task.Run(()=>{string line;while((line=Console.ReadLine())!=null){if(line=="exit")Environment.Exit(0);input.Enqueue(line);}Environment.Exit(0);});
    var urls=Resolve(url,args[2]);
    using var map=MemoryMappedFile.OpenExisting(args[0]);
    using var view=map.CreateViewAccessor();
    byte* basePtr=null;view.SafeMemoryMappedViewHandle.AcquirePointer(ref basePtr);shared=basePtr;
    frame=(byte*)NativeMemory.AlignedAlloc(Size+W*4*32,64);
    var dll=NativeLibrary.Load(Path.Combine(args[1],"libvlc.dll"));
    NativeLibrary.SetDllImportResolver(typeof(Player).Assembly,(name,asm,path)=>name==V?dll:0);
    var inst=libvlc_new(0,0);if(inst==0)throw new Exception("vlc");
    var m=libvlc_media_new_location(inst,urls[0]);if(m==0)throw new Exception("media");
    void Opt(string a)=>libvlc_media_add_option(m,":"+a);
    Opt("network-caching=1500"); Opt("no-video-title-show");Opt("avcodec-hw=none");
    Opt("http-user-agent=Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
    if(url.Contains("bilibili.com")||url.Contains("b23.tv"))Opt("http-referrer=https://www.bilibili.com/");
    if(urls.Length>1)Opt("input-slave="+urls[1]);
    var p=libvlc_media_player_new_from_media(m);if(p==0)throw new Exception("player");
    libvlc_video_set_callbacks(p,(nint)(delegate* unmanaged[Cdecl]<nint,nint*,nint>)&Lock,0,(nint)(delegate* unmanaged[Cdecl]<nint,nint,void>)&Display,0);
    libvlc_video_set_format(p,"RV32",W,H,W*4);
    libvlc_audio_set_volume(p,0);
    if(libvlc_media_player_play(p)!=0)throw new Exception("start");
    bool hold=false,ready=false,running=false;int vol=50;
    var time=Stopwatch.StartNew();long last=-500;
    while(true){
      int st=libvlc_media_player_get_state(p);
      if(st==7)throw new Exception("decode");
      if(st==6){Console.WriteLine("end");Thread.Sleep(Timeout.Infinite);}
      if(!hold && Volatile.Read(ref frames)>0 && st==3){libvlc_media_player_set_pause(p,1);hold=true;}
      if(hold && !ready && st==4)ready=true;
      if(!ready && time.ElapsedMilliseconds>30000)throw new Exception("buffer");
      while(input.TryDequeue(out var line)){
        var a=line.Split(' ');
        if(a[0]=="v"){vol=Math.Clamp(int.Parse(a[1]),0,100);if(running)libvlc_audio_set_volume(p,vol);}
        if(!ready)continue;
        if(a[0]=="seek" && libvlc_media_player_is_seekable(p)!=0)libvlc_media_player_set_time(p,long.Parse(a[1]));
        if(a[0]=="play" && !running){libvlc_media_player_set_pause(p,0);libvlc_audio_set_volume(p,vol);running=true;}
        if(a[0]=="pause" && running){libvlc_media_player_set_pause(p,1);running=false;}
      }
      if(time.ElapsedMilliseconds-last>=200){last=time.ElapsedMilliseconds;Console.WriteLine($"{(ready?"ready":"load")} {libvlc_media_player_get_time(p)} {libvlc_media_player_get_length(p)} {st}");}
      Thread.Sleep(12);
    }
   }catch(Exception ex){Console.WriteLine("error "+(ex.GetType()==typeof(Exception)?ex.Message:ex.GetType().Name));Environment.Exit(1);}
 }
}
