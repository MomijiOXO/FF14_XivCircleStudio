using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using XivCircle;

class FrameClockTests {
    static void Main(string[] args){
        if(FrameClock.NeedsSeek(249,0)||!FrameClock.NeedsSeek(30000,10)||!FrameClock.NeedsSeek(50,5000))
            throw new Exception("Seek threshold");
        foreach(int game in new[]{30,60,90,144,165}){
            var clock=new FrameClock();
            int count=0;
            for(int j=0;j<game*10;j++){
                long stamp=Stopwatch.Frequency*j/game+(j%2)*Stopwatch.Frequency/2000;
                if(clock.Due(stamp)){clock.Present(stamp);count++;}
            }
            if(Math.Abs(count-Math.Min(60,game)*10)>1)throw new Exception($"Refresh {game}: {count}");
        }
        Console.WriteLine("PASS refresh scheduling, jitter and seek thresholds");
        foreach(var path in args){
            var samples=File.ReadAllLines(path).Select(long.Parse).ToArray();
            foreach(int game in new[]{60,90,144,165}){
                var clock=new FrameClock();
                int index=-1,last=-1,oldLast=-1,current=0,old=0;
                long due=0;
                for(int j=0;j<game*8;j++){
                    long stamp=Stopwatch.Frequency*j/game;
                    while(index+1<samples.Length&&samples[index+1]<=stamp)index++;
                    long ms=stamp*1000/Stopwatch.Frequency;
                    if(ms>=due){
                        due=ms+33;
                        if(oldLast!=index){oldLast=index;old++;}
                    }
                    if(clock.Due(stamp)&&index!=last){last=index;clock.Present(stamp);current++;}
                }
                Console.WriteLine($"{path} game {game}: {old/8.0:F2} -> {current/8.0:F2}");
            }
        }
    }
}
