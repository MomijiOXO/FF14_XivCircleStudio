using System;
using System.Threading.Tasks;
using XivCircle;

class TestHybrid {
    record Snapshot(int Seq,string Phase,int Members);
    static async Task Until(Func<bool> condition){
        for(int i=0;i<150;i++){if(condition())return;await Task.Delay(20);}
        throw new Exception("timeout");
    }
    static async Task Main(string[] args) {
        string route=args[0]+"/api/rooms/zone_xcs1_real";
        using var a=new CircleSocket();
        using var b=new CircleSocket();
        a.Start(route,"");b.Start(route,"");
        await Until(()=>a.Online&&b.Online);
        a.Changed();
        var watch=new{peer=new string('a',32)};
        if((await a.Request<Snapshot>(watch))?.Members!=1)throw new Exception("snapshot");
        var add=new{peer=new string('b',32),cmd="add",url="https://example.org/2",@event="e"};
        if((await b.Request<Snapshot>(add))?.Members!=2)throw new Exception("add");
        await Until(a.Changed);
        if((await a.Request<Snapshot>(watch))?.Phase!="loading")throw new Exception("push");
        await Task.Delay(9000);
        if(!a.Online||(await a.Request<Snapshot>(watch))?.Seq!=1)throw new Exception("heartbeat");
        using var fallback=new CircleSocket();
        fallback.Start(args[1]+"/api/rooms/zone_xcs1_real","");
        await Until(fallback.Changed);
        if(fallback.Online||await fallback.Request<Snapshot>(watch)!=null)throw new Exception("fallback");
        Console.WriteLine("PASS .NET socket, push, heartbeat and blocked Upgrade fallback");
    }
}
