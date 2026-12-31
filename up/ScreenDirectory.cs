using System;
using System.Collections.Generic;
using System.Linq;
using XivMediaPlayer.Networking.Models;

namespace XivCircle;

// Read-only placement snapshots. Looking at a sidebar must never join a playback session.
internal sealed class ScreenDirectory {
    // An empty list during a location change or the initial fetch is not a confirmed deletion.
    internal static bool FollowWatchWhenEmpty(string watched,bool all,string editing,string location,
        string confirmedEmpty,bool hasScreen,bool busy)=>
        !InWatch(watched,all,editing)&&!string.IsNullOrEmpty(location)&&location==confirmedEmpty&&!hasScreen&&!busy;
    internal static bool InWatch(string watched,bool all,string owner)=>all||owner==watched;
    internal static bool CanModify(string watched,bool all,string owner,int rights,int mask)=>
        InWatch(watched,all,owner)&&(owner==""||(rights&mask)!=0);
    readonly Dictionary<TvPlacement,string> entries=new();
    internal string Location {get;private set;}="";
    internal void Reset(string location){
        Location=location;
        entries.Clear();
    }
    internal string Owner(TvPlacement tv)=>entries.GetValueOrDefault(tv);
    internal TvPlacement[] Take(string id){
        var rows=entries.Where(p=>p.Value==id).Select(p=>p.Key).ToArray();
        foreach(var tv in rows)entries.Remove(tv);
        return rows;
    }
    internal void Replace(string id,IEnumerable<TvPlacement> screens){
        Take(id);
        foreach(var tv in screens)
            if(tv!=null&&tv.LocationKey==Location&&!string.IsNullOrEmpty(tv.Id))entries[tv]=id;
    }
    internal void Append(List<TvPlacement> rows,string location,string editing,IEnumerable<string> joined){
        if(location!=Location)return;
        var allowed=joined.ToHashSet();
        allowed.Add("");
        foreach(var p in entries)
            if(p.Value!=editing&&allowed.Contains(p.Value))rows.Add(p.Key);
    }
    internal static string[] OtherScopes(string editing,IEnumerable<string> visible,IEnumerable<string> joined){
        var ids=visible.Intersect(joined).ToHashSet();
        ids.Add("");ids.Remove(editing);
        return ids.ToArray();
    }
    internal static List<TvPlacement> ForPlayback(string watched,string editing,List<TvPlacement> editor,
        string location,string sessionLocation,TvPlacement[] snapshot){
        if(watched==editing)return editor;
        if(location!=sessionLocation||snapshot==null)return new();
        return snapshot.Where(t=>t!=null&&t.LocationKey==location).ToList();
    }
}
