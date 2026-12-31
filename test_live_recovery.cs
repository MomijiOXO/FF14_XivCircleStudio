using System;
using XivCircle;
var recovery=new LiveRecovery();
Check(!recovery.Stalled(100,1,true)&&!recovery.Stalled(15099,1,true));
Check(recovery.Stalled(15100,1,true)&&!recovery.Stalled(15200,2,true));
Check(!recovery.Stalled(40000,2,false)&&!recovery.Stalled(40500,2,true));
recovery.Reset();
void Check(bool ok){if(!ok)throw new Exception("Live retry regression");}
long now=500;
foreach(int delay in new[]{1000,2000,4000}){
    Check(!recovery.Retry(now,true)&&recovery.Pending);
    Check(!recovery.Retry(now+delay-1,true));
    now+=delay;
    Check(recovery.Retry(now,true)&&!recovery.Pending);
    recovery.Retry(++now,false);
}
Check(!recovery.Retry(++now,true)&&!recovery.Pending);
recovery.Retry(++now,false);
recovery.Retry(now+60000,false);
Check(!recovery.Retry(now+60001,true)&&recovery.Pending);
recovery.Reset();
Check(!recovery.Pending);
Console.WriteLine("PASS bounded live reconnect, backoff, stable playback recovery and item reset");
