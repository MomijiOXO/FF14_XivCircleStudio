using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace XivCircle;

[Serializable]
public sealed class DanmakuOptions {
    public bool Enabled, Scroll=true, Top=true, Bottom=true, Colors=true, Avoid=true;
    public int Opacity=80, Size=100, Speed=100, Area=50, Density=70;
    internal DanStyle Style(int w,int h)=>new(w,h,Scroll,Top,Bottom,Colors,Avoid,
        Math.Clamp(Size,50,180),Math.Clamp(Speed,50,200),Math.Clamp(Area,10,100),Math.Clamp(Density,1,100));
}
internal record struct DanStyle(int W,int H,bool Scroll,bool Top,bool Bottom,bool Colors,bool Avoid,
    int Size,int Speed,int Area,int Density){
    internal int Font=>Math.Clamp((int)Math.Round(Math.Min(H,W*0.75)*Size/2500),10,48);
    internal int Line=>Font+8;
    internal double Velocity=>W*Speed/600000.0;
}
internal record DanItem(long Start,int Mode,int Color,string Text);
internal record DanSlot(DanItem Item,int Width,int Y,long End){
    internal int X(DanStyle style,long ms)=>Item.Mode==1
        ?style.W-(int)((ms-Item.Start)*style.Velocity):(style.W-Width)/2;
}
internal static class DanTimeline {
    internal static DanItem[] Read(byte[] payload){
        using var data=new MemoryStream(payload);
        int first=0;
        while(first<payload.Length&&payload[first] is 9 or 10 or 13 or 32)first++;
        if(first==payload.Length)throw new InvalidDataException();
        using Stream stream=payload[first] switch{
            60 or 239=>data,
            31=>new GZipStream(data,CompressionMode.Decompress),
            _=>new DeflateStream(data,CompressionMode.Decompress)
        };
        using var reader=XmlReader.Create(stream,new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8000000});
        if(reader.MoveToContent()!=XmlNodeType.Element||reader.Name!="i")throw new InvalidDataException();
        var rows=new List<DanItem>();
        var ids=new HashSet<string>();
        while(rows.Count<30000&&reader.ReadToFollowing("d")){
            using var subtree=reader.ReadSubtree();
            var el=XElement.Load(subtree);
            var p=((string)el.Attribute("p"))?.Split(',');
            if(p==null||p.Length<4||!double.TryParse(p[0],NumberStyles.Float,CultureInfo.InvariantCulture,out var seconds)
                ||!double.IsFinite(seconds)||seconds<0||seconds>604800||!int.TryParse(p[1],out var mode)
                ||mode is <1 or >5||!int.TryParse(p[3],out var color)||color is <0 or >0xffffff)continue;
            var text=el.Value.Trim().Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');
            if(text.Length is 0 or >160||text.Any(char.IsControl))continue;
            if(p.Length>7&&p[7].Length>0&&p[7]!="0"&&!ids.Add(p[7]))continue;
            rows.Add(new((long)Math.Round(seconds*1000),mode<4?1:mode,color,text));
        }
        return rows.OrderBy(x=>x.Start).ToArray();
    }

    // All scrolling comments travel at the same pixel speed, so they cannot overtake.
    internal static DanSlot[] Arrange(DanItem[] rows,DanStyle s,Func<string,int> measure,CancellationToken token){
        int lines=Math.Max(1,s.H*s.Area/100/s.Line);
        var free=new long[lines];
        var clear=new long[lines];
        var result=new List<DanSlot>();
        int density=100,cycle=0;
        foreach(var row in rows){
            token.ThrowIfCancellationRequested();
            if(!(row.Mode switch{1=>s.Scroll,4=>s.Bottom,5=>s.Top,_=>false}))continue;
            if(density<100){density+=s.Density;continue;}
            density+=s.Density-100;
            bool moving=row.Mode==1;
            for(int j=0;j<lines;j++){
                int index=s.Avoid?j:cycle++%lines;
                int lane=row.Mode==4?lines-1-index:index;
                if(s.Avoid&&row.Start<(moving?free:clear)[lane])continue;
                int w=Math.Clamp(measure(row.Text),1,moving?s.W*2:s.W);
                long end=row.Start+(moving?(long)Math.Ceiling((s.W+w)/s.Velocity):4000);
                free[lane]=moving?row.Start+(long)Math.Ceiling((w+12)/s.Velocity):end;
                clear[lane]=Math.Max(end,clear[lane]);
                result.Add(new(row,w,lane*s.Line,end));
                break;
            }
        }
        return result.ToArray();
    }
}
