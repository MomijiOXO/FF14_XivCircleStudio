namespace XivCircle;

internal sealed class LiveRecovery {
    int attempts;
    long due,healthySince;
    int sequence;
    long lastFrameAt;
    internal bool Stalled(long now,int current,bool playing){
        if(!playing||sequence!=current||lastFrameAt==0){sequence=current;lastFrameAt=now;return false;}
        return now-lastFrameAt>=15000;
    }
    internal bool Pending=>due!=0;
    internal void Reset(){attempts=0;due=healthySince=lastFrameAt=0;}
    internal bool Retry(long now,bool interrupted){
        if(!interrupted){
            due=0;
            if(healthySince==0)healthySince=now;
            if(now-healthySince>=60000)attempts=0;
            return false;
        }
        healthySince=0;
        if(attempts>=3)return false;
        if(due==0)due=now+(1000L<<attempts);
        if(now<due)return false;
        due=0;attempts++;
        return true;
    }
}
