using System;
using System.Collections.Generic;

namespace XivCircle;

// Local only. Negative levels preserve the last nonzero volume while muted.
[Serializable]
public sealed class ScreenSound {
    public bool Unified {get;set;}=true;
    public Dictionary<string,Dictionary<string,int>> Levels {get;set;}=new();

    internal int Read(string context,string id,int fallback){
        if(!Unified && Levels!=null && Levels.TryGetValue(context,out var row) && row!=null &&
           row.TryGetValue(id,out int value))return Math.Clamp(value,0,100);
        return Math.Clamp(fallback,0,100);
    }

    internal void Write(string context,string id,int value,int fallback){
        if(Unified||string.IsNullOrEmpty(id))return;
        Levels??=new();
        if(!Levels.TryGetValue(context,out var row)||row==null)Levels[context]=row=new();
        int last=row.TryGetValue(id,out int old)?Math.Abs(Math.Clamp(old,-100,100)):fallback;
        row[id]=value<=0?-Math.Clamp(last>0?last:45,1,100):Math.Min(value,100);
    }

    internal void Toggle(string context,string id,int fallback){
        if(Unified||string.IsNullOrEmpty(id))return;
        int level=Read(context,id,fallback);
        int restore=45;
        if(Levels!=null&&Levels.TryGetValue(context,out var row)&&row!=null&&row.TryGetValue(id,out int old)&&old<0)
            restore=-Math.Max(-100,old);
        Write(context,id,level==0?restore:0,fallback);
    }

    // Several screens can display the same decoder. Render the audio once, without summing copies.
    internal int Mix<T>(string context,IReadOnlyList<T> screens,Func<T,string> getId,int fallback){
        if(Unified||screens.Count==0)return fallback;
        int level=0;
        for(int i=0;i<screens.Count;i++)
            level=Math.Max(level,Read(context,getId(screens[i]),fallback));
        return level;
    }
}
