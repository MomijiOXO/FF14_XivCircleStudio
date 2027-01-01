using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace XivCircle;

// One outstanding request per Controller. "changed" invalidates the local snapshot;
// the next read is authorized again and never shares another member's rights.
internal sealed class CircleSocket : IDisposable {
    readonly CancellationTokenSource lifetime = new();
    ClientWebSocket socket;
    TaskCompletionSource<string> reply;
    int dirty, connecting;
    long retryAt;
    public bool Cancelled => lifetime.IsCancellationRequested;
    public bool Online => Volatile.Read(ref socket)?.State == WebSocketState.Open;
    public bool Changed() => Interlocked.Exchange(ref dirty,0)!=0;

    public void Start(string route,string token) {
        if (Online || Environment.TickCount64 < Interlocked.Read(ref retryAt) ||
            lifetime.IsCancellationRequested || Interlocked.CompareExchange(ref connecting,1,0)!=0) return;
        _ = Listen(route,token);
    }
    async Task Listen(string route,string token) {
        using var ws = new ClientWebSocket();
        using var transport = new HttpMessageInvoker(new SocketsHttpHandler {
            AllowAutoRedirect=false, UseCookies=false
        });
        try {
            ws.Options.KeepAliveInterval=TimeSpan.FromSeconds(5);
            ws.Options.KeepAliveTimeout=TimeSpan.FromSeconds(5);
            var uri=new UriBuilder(route+"/circle");
            uri.Scheme=uri.Scheme=="https"?"wss":"ws";
            uri.Path=uri.Path.Replace("/api/rooms/","/api/rooms/ws/");
            if(!string.IsNullOrEmpty(token))ws.Options.SetRequestHeader("X-Circle-Key",token);
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
                timeout.CancelAfter(3500);
                await ws.ConnectAsync(uri.Uri,transport,timeout.Token).ConfigureAwait(false);
            }
            Volatile.Write(ref socket,ws);
            Interlocked.Exchange(ref dirty,1);
            var buf=new byte[16384];
            using var message=new MemoryStream();
            while(!lifetime.IsCancellationRequested) {
                var r=await ws.ReceiveAsync(buf.AsMemory(),lifetime.Token).ConfigureAwait(false);
                if(r.MessageType!=WebSocketMessageType.Text || message.Length+r.Count>1048576) break;
                message.Write(buf,0,r.Count);
                if(!r.EndOfMessage)continue;
                string text=System.Text.Encoding.UTF8.GetString(message.GetBuffer(),0,(int)message.Length);
                message.SetLength(0);
                if(text=="changed") Interlocked.Exchange(ref dirty,1);
                else Volatile.Read(ref reply)?.TrySetResult(text);
            }
        } catch(Exception) { /* HTTP remains available even if Upgrade is blocked. */ }
        finally {
            Volatile.Write(ref socket,null);
            Volatile.Read(ref reply)?.TrySetResult(null);
            Interlocked.Exchange(ref retryAt,Environment.TickCount64+30000);
            Interlocked.Exchange(ref dirty,1);
            Interlocked.Exchange(ref connecting,0);
        }
    }
    public async Task<T> Request<T>(object data) where T:class {
        var ws=Volatile.Read(ref socket);
        if(ws?.State!=WebSocketState.Open)return null;
        var response=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref reply,response);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(2500);
        try {
            await ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(data).AsMemory(),WebSocketMessageType.Text,true,timeout.Token).ConfigureAwait(false);
            var raw=await response.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
            if(raw==null)return null;
            using var doc=JsonDocument.Parse(raw);
            int code=doc.RootElement[0].GetInt32();
            if(code!=200)throw new HttpRequestException("同步请求失败 "+code,null,(HttpStatusCode)code);
            return doc.RootElement[1].Deserialize<T>(JsonSerializerOptions.Web);
        } catch(HttpRequestException){throw;}
        catch(Exception) { if(ws.State==WebSocketState.Open)ws.Abort();return null; }
        finally { Volatile.Write(ref reply,null); }
    }
    public void Dispose() => lifetime.Cancel();
}
