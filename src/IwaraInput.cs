using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// One local, fixed upstream per progressive Iwara stream. Ends with the player.
sealed class IwaraInput : IDisposable {
    readonly Uri source;
    readonly string path="/"+Guid.NewGuid().ToString("N")+"/video.mp4";
    readonly TcpListener listener=new(IPAddress.Loopback,0);
    readonly HttpClient http;
    readonly CancellationTokenSource stop=new();
    readonly SemaphoreSlim slots=new(4);
    public string LocalUrl {get;}
    public IwaraInput(string url,string proxy,string agent,string referer){
        source=new Uri(url);
        http=new HttpClient(new HttpClientHandler{Proxy=new WebProxy(proxy),UseCookies=false,MaxAutomaticRedirections=5}){Timeout=TimeSpan.FromSeconds(25)};
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",string.IsNullOrEmpty(agent)?"Mozilla/5.0":agent);
        if(Uri.TryCreate(referer,UriKind.Absolute,out var page)&&page.Scheme is "http" or "https")http.DefaultRequestHeaders.Referrer=page;
        listener.Start(4);
        LocalUrl="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+path;
        _=Accept(stop.Token);
    }
    async Task Accept(CancellationToken ct){
        try{
            while(!ct.IsCancellationRequested){
                var client=await listener.AcceptTcpClientAsync(ct);
                if(!slots.Wait(0)){client.Dispose();continue;}
                _=Serve(client,ct);
            }
        }catch(Exception e) when(e is SocketException or ObjectDisposedException or OperationCanceledException){}
    }
    async Task Serve(TcpClient client,CancellationToken ct){
        using(client)
        try{
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(5000);
            var io=client.GetStream();
            var buf=new byte[8192];
            int n=0;
            string headers;
            do{
                if(n==buf.Length)return;
                int read=await io.ReadAsync(buf.AsMemory(n),deadline.Token);
                if(read==0)return;
                n+=read;
                headers=Encoding.ASCII.GetString(buf,0,n);
            }while(!headers.Contains("\r\n\r\n"));
            var lines=headers.Split("\r\n");
            var request=lines[0].Split(' ');
            if(request.Length!=3||request[1]!=path||request[0] is not ("GET" or "HEAD"))return;
            bool head=request[0]=="HEAD";
            using var msg=new HttpRequestMessage(head?HttpMethod.Head:HttpMethod.Get,source);
            foreach(var line in lines){
                if(line=="")break;
                if(!line.StartsWith("Range:",StringComparison.OrdinalIgnoreCase))continue;
                if(!RangeHeaderValue.TryParse(line[6..].Trim(),out var range)||range.Unit!="bytes"||range.Ranges.Count!=1)return;
                msg.Headers.Range=range;
            }
            using var result=await http.SendAsync(msg,HttpCompletionOption.ResponseHeadersRead,ct);
            var h=result.Content.Headers;
            var response=new StringBuilder($"HTTP/1.1 {(int)result.StatusCode} {result.StatusCode}\r\nConnection: close\r\n");
            if(h.ContentLength is long length)response.Append($"Content-Length: {length}\r\n");
            if(h.ContentRange!=null)response.Append($"Content-Range: {h.ContentRange}\r\n");
            if(h.ContentRange!=null||result.Headers.AcceptRanges.Contains("bytes"))response.Append("Accept-Ranges: bytes\r\n");
            response.Append("Content-Type: video/mp4\r\n\r\n");
            await io.WriteAsync(Encoding.ASCII.GetBytes(response.ToString()),ct);
            if(!head&&result.IsSuccessStatusCode){
                using var body=await result.Content.ReadAsStreamAsync(ct);
                while(true){
                    deadline.CancelAfter(30000);
                    int read=await body.ReadAsync(buf,deadline.Token);
                    if(read==0)break;
                    await io.WriteAsync(buf.AsMemory(0,read),deadline.Token);
                }
            }
        }catch(Exception e) when(e is IOException or SocketException or HttpRequestException or OperationCanceledException or ObjectDisposedException){}
        finally{slots.Release();}
    }
    public void Dispose(){stop.Cancel();listener.Stop();http.Dispose();stop.Dispose();}
}
