namespace XivCircle;

// Only advance after a fresh room snapshot, and only for the episode the user saw.
internal sealed record EpisodeSkip(int Seq,long Generation,long Deadline,string Added=null) {
    internal static bool ShouldLookup(bool enabled,int queued,string candidate,bool supported)=>
        enabled&&queued==0&&string.IsNullOrEmpty(candidate)&&supported;
    internal bool Current(int seq,bool enabled,long now)=>Seq==seq&&enabled&&now<=Deadline;
    internal bool CanSuggest(long generation,int queued)=>Added==null&&generation==Generation&&queued==0;
    internal bool CanPlay(long generation,string[] queue,string note)=>
        Added!=null&&generation==Generation+1&&queue.Length==1&&queue[0]==Added&&string.IsNullOrEmpty(note);
}
