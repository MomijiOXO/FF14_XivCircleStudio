using System;
using XivMediaPlayer.Windows;
void Check(bool ok){if(!ok)throw new Exception("Invalid seek target");}
Check(SeekTime.TryParse("0","00",1,out long t)&&t==0);
Check(SeekTime.TryParse("02","09",130000,out t)&&t==129000);
Check(SeekTime.TryParse("121","59",7320000,out t)&&t==7319000);
foreach(var value in new[]{"","-1","+3","1.2","60","90","abc","9999999999999"})
    Check(!SeekTime.TryParse("1",value,999999,out _));
Check(!SeekTime.TryParse("1","30",90000,out _));
Check(!SeekTime.TryParse("0","00",0,out _));
Check(!SeekTime.TryParse("-1","00",40000,out _));
Console.WriteLine("PASS minute/second seek, long videos, invalid inputs and duration limits");
