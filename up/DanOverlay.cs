using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace XivCircle;

// Glyph rasterization and lane assignment run off the draw thread. Only the
// visible strips are blended into the local frame, before the shared GPU upload.
internal sealed class DanOverlay : IDisposable {
    internal string Status {get;private set;}="";
    internal int Revision {get;private set;}
    CancellationTokenSource source;
    Task<DanItem[]> fetch;
    DanItem[] rows;
    DanStyle? current;
    Task<Layout> building;
    Layout layout;
    int opacity;
    long lastPosition=-1,lastAdvance,lastTick;
    double cursor;
    internal long Clock(long target,long local,bool playing,long now){
        if(!playing||local<0){lastPosition=-1;return target;}
        // Interpolate sparse decoder reports using a monotonic local clock.
        // Network corrections must not move scrolling text back and forth.
        long age=Math.Max(0,now-lastAdvance);
        if(lastPosition<0 || (local!=lastPosition &&
           (local<lastPosition-500 || local-lastPosition>age+750))){
            cursor=Math.Abs(target-local)<250?target:local;
            lastAdvance=lastTick=now;
            lastPosition=local;
            return (long)cursor;
        }
        if(local!=lastPosition){lastPosition=local;lastAdvance=now;age=0;}
        long step=Math.Max(0,now-lastTick);
        lastTick=now;
        double predicted=cursor+step;
        double error=local+Math.Min(age,450)-predicted;
        // Converge gently, and hold the last position on a decoder stall.
        double next=predicted+Math.Clamp(error*0.04,-step*0.08,step*0.08);
        cursor=Math.Max(cursor,Math.Min(next,local+450));
        return (long)Math.Round(cursor);
    }
    bool active;
    internal void Reset(){
        source?.Cancel();source?.Dispose();source=null;
        layout=null;building=null;fetch=null;rows=null;current=null;
        active=false;lastPosition=-1;Status="";Revision++;
    }
    public void Dispose()=>Reset();

    internal void Update(DanmakuOptions settings,string url,int quality,bool proxy,bool live){
        if(!settings.Enabled||live||string.IsNullOrEmpty(url)){
            if(active)Reset();
            return;
        }
        if(!active){
            active=true;
            if(BiliLookup.Parse(url,quality,proxy) is not {} key){Status="仅支持 B 站普通视频";return;}
            Status="正在获取弹幕…";
            source=new();
            var token=source.Token;
            fetch=Task.Run(async ()=>{
                try{
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(10000);
                    return DanTimeline.Read(await BiliLookup.Comments(key,timeout.Token).ConfigureAwait(false));
                }catch(Exception){return null;}
            });
        }
        if(fetch?.IsCompleted==true){
            rows=fetch.Result;fetch=null;
            Status=rows==null?"获取弹幕失败，可重试":$"已获取 {rows.Length} 条弹幕";
        }
        if(opacity!=settings.Opacity){opacity=Math.Clamp(settings.Opacity,0,100);Revision++;}
    }

    internal bool Prepare(DanStyle style,long time){
        if(rows==null||rows.Length==0||opacity==0)return false;
        if(current!=style){
            current=style;
            source.Cancel();source.Dispose();source=new();
            var token=source.Token;
            var data=rows;
            layout=null;Revision++;
            building=Task.Run(()=>{
                try{return new Layout(data,style,token);}
                catch(Exception){return null;}
            });
        }
        if(building?.IsCompleted==true){
            layout=building.Result;building=null;
            if(layout==null)Status="弹幕排版失败，可重试";
        }
        if(layout==null)return false;
        if(layout.Refresh(time))Revision++;
        return true;
    }
    internal void Paint(byte[] pixels,long time)=>layout?.Draw(pixels,time,opacity);

    internal sealed class Layout {
        readonly DanStyle style;
        readonly DanSlot[] slots;
        readonly CancellationToken token;
        internal record Strip(DanSlot Slot,byte[] Pixels);
        Strip[] visible=Array.Empty<Strip>();
        Task<Strip[]> pending;
        long from=-1,until=-1;
        public Layout(DanItem[] items,DanStyle s,CancellationToken cancel){
            style=s;token=cancel;
            using var bmp=new Bitmap(1,1);
            using var g=Graphics.FromImage(bmp);
            using var font=new Font("Microsoft YaHei UI",s.Font,FontStyle.Bold,GraphicsUnit.Pixel);
            using var format=StringFormat.GenericTypographic;
            slots=DanTimeline.Arrange(items,s,t=>(int)Math.Ceiling(g.MeasureString(t,font,10000,format).Width)+8,cancel);
        }
        internal bool Refresh(long time){
            bool changed=false;
            if(pending?.IsCompleted==true){
                visible=pending.Result;pending=null;changed=true;
            }
            if(pending==null&&(time<from||time>=until)){
                from=time;until=time+500;
                var cache=visible;
                pending=Task.Run(()=>{
                    try{return Render(time,cache);}
                    catch(Exception){return Array.Empty<Strip>();}
                });
            }
            return changed;
        }
        Strip[] Render(long time,Strip[] cache){
            var list=new List<Strip>();
            using var face=new Font("Microsoft YaHei UI",style.Font,FontStyle.Bold,GraphicsUnit.Pixel);
            using var font=face.FontFamily;
            using var format=StringFormat.GenericTypographic;
            using var outline=new Pen(Color.Black,Math.Max(2,style.Font/9f)){LineJoin=LineJoin.Round};
            int lo=0,hi=slots.Length;
            while(lo<hi){
                int mid=(lo+hi)/2;
                if(slots[mid].Item.Start<time-36000)lo=mid+1;else hi=mid;
            }
            for(int i=lo;i<slots.Length&&slots[i].Item.Start<=time+1200&&list.Count<64;i++){
                token.ThrowIfCancellationRequested();
                var slot=slots[i];
                if(slot.End<=time)continue;
                var existing=Array.Find(cache,x=>ReferenceEquals(x.Slot,slot));
                if(existing!=null){list.Add(existing);continue;}
                using var bmp=new Bitmap(slot.Width,style.Line,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(bmp)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    using var path=new GraphicsPath();
                    path.AddString(slot.Item.Text,font,(int)FontStyle.Bold,style.Font,Point.Empty,format);
                    var b=path.GetBounds();
                    if(b.Width<=0||b.Height<=0)continue;
                    float scale=Math.Min(1,Math.Min((slot.Width-4)/b.Width,(style.Line-4)/b.Height));
                    if(scale<=0)continue;
                    using var transform=new Matrix(scale,0,0,scale,(slot.Width-b.Width*scale)/2-b.X*scale,(style.Line-b.Height*scale)/2-b.Y*scale);
                    path.Transform(transform);
                    var rgb=style.Colors?slot.Item.Color:0xffffff;
                    using var brush=new SolidBrush(Color.FromArgb(unchecked((int)0xff000000)|rgb));
                    g.DrawPath(outline,path);g.FillPath(brush,path);
                }
                var data=bmp.LockBits(new Rectangle(0,0,bmp.Width,bmp.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                var bytes=new byte[slot.Width*style.Line*4];
                try{Marshal.Copy(data.Scan0,bytes,0,bytes.Length);}
                finally{bmp.UnlockBits(data);}
                list.Add(new(slot,bytes));
            }
            return list.ToArray();
        }
        internal void Draw(byte[] pixels,long time,int opacity){
            foreach(var strip in visible){
                var slot=strip.Slot;
                if(time<slot.Item.Start||time>=slot.End)continue;
                int x=slot.X(style,time);
                int start=Math.Max(0,-x),stop=Math.Min(slot.Width,style.W-x);
                for(int y=0;y<style.Line&&slot.Y+y<style.H;y++){
                    int src=(y*slot.Width+start)*4,dst=((y+slot.Y)*style.W+x+start)*4;
                    for(int i=start;i<stop;i++,src+=4,dst+=4){
                        var bytes=strip.Pixels;
                        if(bytes[src+3]==0)continue;
                        int remain=25500-bytes[src+3]*opacity;
                        for(int c=0;c<3;c++)
                            pixels[dst+c]=(byte)((pixels[dst+c]*remain+bytes[src+c]*opacity*255+12750)/25500);
                    }
                }
            }
        }
    }
}
