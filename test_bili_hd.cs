using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using XivCircle;
static void Check(bool ok){if(!ok)throw new Exception("Bili HD regression");}
using var json=JsonDocument.Parse("""
{"video":[{"id":64,"baseUrl":"https://a.bilivideo.com/720","codecs":"avc1","bandwidth":900},{"id":80,"baseUrl":"https://a.bilivideo.com/1080","codecs":"avc1","bandwidth":1200},{"id":112,"baseUrl":"https://a.bilivideo.com/high","codecs":"avc1","bandwidth":2200},{"id":116,"baseUrl":"https://bad.example/","codecs":"avc1","bandwidth":9999}],"audio":[{"baseUrl":"https://a.bilivideo.com/audio","bandwidth":120}]}
""");
var d=json.RootElement;
Check(BiliStream.Choose(d,1080,true,true).Quality==112);
Check(BiliStream.Choose(d,1080,false,false).Quality==80);
Check(BiliStream.Choose(d,720,true,true).Quality==64);
Check(BiliStream.Choose(d,480,true,false)==null);
var folder=Directory.CreateTempSubdirectory("circle-qr-");
try{
    string f=Path.Combine(folder.FullName,"test.txt");
    File.WriteAllText(f,"evilbilibili.com\tTRUE\t/\tTRUE\t0\tSESSDATA\tignored\n#HttpOnly_.bilibili.com\tTRUE\t/\tTRUE\t0\tSESSDATA\tabc%2C123\n");
    Check(BiliAccount.Import(f)=="abc%2C123");
    using var account=new BiliAccount(folder.FullName,true);
    Console.WriteLine("PASS stream preferences, domain filtering, import");
    if(args.Length>0){
        account.Start("scan",true);
        for(int i=0;i<120&&account.Matrix==null&&account.Busy;i++){await Task.Delay(100);account.Tick();}
        Console.WriteLine(account.Status);
        Check(account.Matrix?.Length>20);
        await Task.Delay(3200);
        account.Tick();Check(account.Busy);
        account.Stop();account.Tick();Check(account.Matrix==null&&!account.Busy&&account.Session==null);
        Console.WriteLine("PASS QR generation, polling, cancellation");
        var key=BiliLookup.Parse("https://www.bilibili.com/video/BV1fvUKzpEMZ/",1080,true).Value;
        var stream=await BiliStream.Fetch(key,null,1080,true,true);
        Console.WriteLine("Anonymous DASH: "+(stream==null?"fallback":BiliStream.Label(stream.Quality)));
    }
}finally{File.Delete(Path.Combine(folder.FullName,"test.txt"));folder.Delete();}
