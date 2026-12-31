using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using XivMediaPlayer.Networking.Models;

namespace XivCircle;

public partial class Controller {
    readonly Dictionary<string,Controller> views=new();
    readonly bool secondary;
    bool denied;
    internal string LocalId(string id)=>id.StartsWith(scope+".",StringComparison.Ordinal)?id[(scope.Length+1)..]:id;
    internal string AudioKey=>root+"|"+ScopePath+"|"+key;
    internal Controller ViewFor(TvPlacement tv){
        if(!all||tv?.Id==null)return null;
        if(editing!=scope && host.RoomTvPlacements.Contains(tv))return views.GetValueOrDefault(editing);
        int split=tv.Id.IndexOf('.');
        return split>=0&&views.TryGetValue(tv.Id[..split],out var v)&&v.state!=null&&
               Array.IndexOf(v.state.Screens,tv)>=0?v:null;
    }
    internal List<TvPlacement> WatchingScreens(List<TvPlacement> editor){
        return ScreenDirectory.ForPlayback(scope,editing,editor,host.LocationKey,key,state?.Screens);
    }
    internal void AppendViews(List<TvPlacement> screens,List<TvPlacement> editor){
        if(all)foreach(var v in views.Values)if(v.key==host.LocationKey){
            if(v.scope==editing)screens.AddRange(editor);
            else if(v.state!=null)screens.AddRange(v.state.Screens);
        }
    }
    // Each additional scope owns a player and a synchronization session, never UI callbacks.
    Controller(Controller owner,string id){
        secondary=true;host=owner.host;pi=owner.pi;client=owner.client;gui=owner.gui;
        textures=owner.textures;objects=owner.objects;cfg=owner.cfg;profile=owner.profile;
        root=owner.root;scope=id;groups=owner.groups;rights=Private?Active?.Rights??0:127;
        volume=cfg.Volume;
    }
    void ClearViews(){
        foreach(var v in views.Values){v.Change("");v.http.Dispose();}
        views.Clear();
    }
    internal static HashSet<string> AdditionalScopes(string primary,IEnumerable<string> visible,IEnumerable<string> joined){
        var desired=new HashSet<string>(visible);
        desired.IntersectWith(joined);
        desired.Add("");desired.Remove(primary);
        return desired;
    }
    void TickViews(){
        var desired=AdditionalScopes(scope,visibleScopes,groups.Select(g=>g.Id));
        foreach(var id in views.Keys.Where(id=>!desired.Contains(id)).ToArray()){
            var old=views[id];views.Remove(id);old.Change("");old.http.Dispose();
        }
        foreach(var id in desired){
            if(!views.TryGetValue(id,out var v))views[id]=v=new Controller(this,id);
            v.groups=groups;
            v.Tick();
            if(v.denied){
                visibleScopes=visibleScopes.Where(x=>x!=id).ToArray();refreshAt=0;
            }
            if(v.state!=null)v.ApplyOutput(cfg.Sound.Mix(v.AudioKey,v.state.Screens,t=>v.LocalId(t.Id),cfg.Volume));
        }
    }
    void DrawFocus(){
        if(Transferring)return;
        ImGui.TextWrapped("可在各屏幕底部粘贴链接。当前播放控制范围："+Category);
        foreach(var v in views.Values){
            if(v.state==null||v.state.Screens.Length==0)continue;
            ImGui.PushID(v.scope+"focus");
            bool focus=ImGui.SmallButton("控制播放");
            ImGui.SameLine();ImGui.TextUnformatted(v.Category+" · "+v.state.Screens.Length+" 块 "+v.ScreenStatus);
            ImGui.PopID();
            if(focus){SwitchScope(v.scope,true);return;}
        }
    }
    internal void ScreenClick(float x,float y,string id,int step){
        if(y>0.95f&&y<0.975f&&x>=0.28f&&x<=0.60f){
            int level=Math.Clamp((int)Math.Round((x-0.32f)*100/0.28f),0,100);
            if(cfg.Sound.Unified){
                if(x<0.32f)Mute();else SetVolume(level);
            }else if(x<0.32f)cfg.Sound.Toggle(AudioKey,id,cfg.Volume);
            else cfg.Sound.Write(AudioKey,id,level,cfg.Volume);
            host.Config.Save();return;
        }
        if(y<=0.85f||y>=0.95f)return;
        if(y>0.90f&&y<0.92f&&x>=0.32f&&x<=0.60f&&Length>0)Seek((long)(Length*(x-0.32f)/0.28f));
        else if(x>=0.02f&&x<=0.06f)Seek(0);
        else if(x>=0.07f&&x<=0.11f)Seek(Math.Max(0,Position-step*1000L));
        else if(x>=0.12f&&x<=0.16f)Toggle();
        else if(x>=0.17f&&x<=0.21f)Seek(Position+step*1000L);
        else if(x>=0.22f&&x<=0.26f)Control("next");
        else if(x>=0.27f&&x<=0.31f)Control("stop");
        else if(x>=0.74f&&x<=0.78f)Reload();
        else if(x>=0.80f&&x<=0.84f)host.PrintChat("[同看] "+Category);
        else if(x>=0.85f&&x<=0.89f)Submit(ImGui.GetClipboardText()??"");
    }
}
