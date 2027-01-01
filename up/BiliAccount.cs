using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using QRCoder;

namespace XivCircle;
internal sealed class BiliAccount : IDisposable {
    const string Passport="https://passport.bilibili.com/x/passport-login/web/qrcode/";
    const string Nav="https://api.bilibili.com/x/web-interface/nav";
    readonly string path;
    internal string Session {get;private set;}
    internal string Status="未登录";
    internal BitArray[] Matrix;
    internal bool Busy=>pending!=null;
    CancellationTokenSource cancel;
    Task<(string Cookie,string Message)> pending;
    readonly System.Collections.Concurrent.ConcurrentQueue<(CancellationToken Id,string Status,BitArray[] Image)> updates=new();
    internal BiliAccount(string directory,bool proxy){
        path=Path.Combine(directory,"bili-session.bin");
        if(File.Exists(path)){
            try{
                Session=Valid(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)));
                Start("check",proxy);
            }catch{Status="无法读取本机登录，请重新扫码";}
        }
    }
    internal static HttpClient Client(bool proxy,CookieContainer cookies=null){
        var handler=new SocketsHttpHandler{UseCookies=cookies!=null,UseProxy=proxy,AllowAutoRedirect=false};
        if(cookies!=null)handler.CookieContainer=cookies;
        var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=4194304};
        client.DefaultRequestHeaders.Referrer=new Uri("https://www.bilibili.com/");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
        return client;
    }
    internal static async Task<JsonElement> Get(HttpClient client,string url,CancellationToken ct,string cookie=null){
        using var req=new HttpRequestMessage(HttpMethod.Get,url);
        if(cookie!=null){
            if(req.RequestUri.Host!="api.bilibili.com"||req.RequestUri.Scheme!="https")throw new InvalidDataException();
            req.Headers.Add("Cookie","SESSDATA="+Valid(cookie));
        }
        using var resp=await client.SendAsync(req,ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
        var root=doc.RootElement;
        int code=root.GetProperty("code").GetInt32();
        if(code!=0&&!(code==-101&&url==Nav))throw new InvalidDataException();
        return root.GetProperty("data").Clone();
    }
    static string Valid(string s){
        if(string.IsNullOrEmpty(s)||s.Length>4096)throw new InvalidDataException();
        foreach(char c in s)if(c<33||c>126||c==';'||c=='"')throw new InvalidDataException();
        return s;
    }
    internal static string Import(string file){
        if(!Path.IsPathFullyQualified(file)||file.StartsWith(@"\\")||!file.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)
            ||new FileInfo(file).Length>4194304)throw new InvalidDataException();
        foreach(var line in File.ReadLines(file)){
            var f=(line.StartsWith("#HttpOnly_")?line[10..]:line).Split('\t');
            if(f.Length==7&&f[0].TrimStart('.') is "bilibili.com" or "www.bilibili.com" or "api.bilibili.com"&&f[5]=="SESSDATA")return Valid(f[6]);
        }
        throw new InvalidDataException();
    }
    internal void Stop(){
        cancel?.Cancel();cancel?.Dispose();cancel=null;pending=null;Matrix=null;
        Status=Session==null?"未登录":"已保存本机登录";
    }
    public void Dispose(){Stop();Session=null;}
    internal void Logout(){
        Dispose();
        try{File.Delete(path);Status="已退出本机登录";}catch{Status="本机凭据删除失败，请检查文件权限";}
    }
    internal void Start(string mode,bool proxy,string file=""){
        Stop();cancel=new(TimeSpan.FromSeconds(150));var token=cancel.Token;
        string prior=Session;
        Status=mode=="scan"?"正在生成二维码…":"正在检查登录…";
        pending=Task.Run(async ()=>{
            try{
                string session=prior;
                if(mode=="import")session=Import(file);
                if(mode=="scan"){
                    var jar=new CookieContainer();
                    using var login=Client(proxy,jar);
                    var qr=await Get(login,Passport+"generate",token);
                    string link=qr.GetProperty("url").GetString();
                    var uri=new Uri(link);
                    if(uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||uri.Host is not ("passport.bilibili.com" or "account.bilibili.com"))throw new InvalidDataException();
                    string key=Uri.EscapeDataString(qr.GetProperty("qrcode_key").GetString());
                    using var data=QRCodeGenerator.GenerateQrCode(link,QRCodeGenerator.ECCLevel.M);
                    updates.Enqueue((token,"请用哔哩哔哩 App 扫码",data.ModuleMatrix.ToArray()));
                    bool scanned=false;
                    while(true){
                        await Task.Delay(2000,token);
                        var poll=await Get(login,Passport+"poll?qrcode_key="+key,token);
                        int state=poll.GetProperty("code").GetInt32();
                        if(state==86038)return ((string)null,"二维码已过期，请重新扫码");
                        if(state==86101)continue;
                        if(state==86090){
                            if(!scanned)updates.Enqueue((token,"已扫码，请在手机上确认",null));
                            scanned=true;continue;
                        }
                        if(state!=0)throw new InvalidDataException();
                        session=Valid(jar.GetCookies(new Uri(Nav))["SESSDATA"]?.Value);
                        break;
                    }
                }
                using var client=Client(proxy);
                var user=await Get(client,Nav,token,session);
                if(!user.GetProperty("isLogin").GetBoolean())return ((string)null,mode=="check"?"登录已失效，请重新扫码":"新凭据无效，请重新扫码");
                bool vip=user.TryGetProperty("vipStatus",out var v)&&v.GetInt32()==1;
                return (session,vip?"已登录 · 大会员":"已登录 · 普通账号");
            }catch(OperationCanceledException){return ((string)null,"请求超时，请重试");}
            catch(Exception){return ((string)null,mode=="import"?"导入失败，请检查 B 站 cookies.txt 和网络":"登录检查失败，请检查网络后重试");}
        });
    }
    internal void Tick(){
        while(updates.TryDequeue(out var u))if(cancel!=null&&u.Id==cancel.Token){Status=u.Status;Matrix=u.Image;}
        if(pending?.IsCompleted!=true)return;
        var result=pending.Result;
        Stop();Status=result.Message;
        if(result.Cookie==null){
            if(Status.StartsWith("登录已失效"))Session=null;
            return;
        }
        if(Session==result.Cookie)return;
        Session=result.Cookie;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path+".tmp",ProtectedData.Protect(Encoding.UTF8.GetBytes(Session),null,DataProtectionScope.CurrentUser));
            File.Move(path+".tmp",path,true);
        }catch{Status="已登录，但未能保存到本机";}
    }
}
