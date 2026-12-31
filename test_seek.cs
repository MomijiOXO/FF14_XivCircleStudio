using System;
using XivMediaPlayer.Windows;
void Check(bool ok){if(!ok)throw new Exception("Invalid seek target");}
Check(SeekTime.Format(-1)=="00:00"&&SeekTime.Format(59999)=="00:59");
Check(SeekTime.Format(60000)=="01:00"&&SeekTime.Format(1193000)=="19:53");
Check(SeekTime.Format(7319000)=="121:59");
Check(SeekTime.Progress(332000,1193000)=="05:32 / 19:53");
Check(SeekTime.Progress(4520000,7200000)=="75:20 / 120:00");
Check(SeekTime.TryParse("0","00",1,out long t)&&t==0);
Check(SeekTime.TryParse("02","09",130000,out t)&&t==129000);
Check(SeekTime.TryParse("121","59",7320000,out t)&&t==7319000);
foreach(var value in new[]{"","-1","+3","1.2","60","90","abc","9999999999999"})
    Check(!SeekTime.TryParse("1",value,999999,out _));
Check(!SeekTime.TryParse("1","30",90000,out _));
Check(!SeekTime.TryParse("0","00",0,out _));
Check(!SeekTime.TryParse("-1","00",40000,out _));
Console.WriteLine("PASS minute/second seek, long videos, invalid inputs and duration limits");
