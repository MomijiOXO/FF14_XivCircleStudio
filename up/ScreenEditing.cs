using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using XivMediaPlayer.Networking.Models;

namespace XivCircle;

public partial class Controller {
    string editing="";
    ScreenDirectory directory=new();
    Task<ScreenDirectory> directoryTask;
    long directoryAt;
    bool editorOpen;
    WatchGroup EditingGroup=>groups.FirstOrDefault(g=>g.Id==editing);
    internal bool EditingPrivate=>editing!="";
    internal string EditPath=>EditingPrivate?"groups/"+editing+"/":"";
    internal string EditSecret=>EditingPrivate?profile.Secret:"";
    internal bool CanEdit(int mask)=>ScreenDirectory.CanModify(scope,all,editing,EditingGroup?.Rights??0,mask);
    internal string EditingLabel=>EditingPrivate?Label(EditingGroup):"公开";
    internal bool EditingVisible=>ScreenDirectory.InWatch(scope,all,editing);
    internal bool ScreenVisible(TvPlacement tv)=>ScreenDirectory.InWatch(scope,all,SidebarScope(tv));
    internal bool CanFocusScreen=>!host.PlacementBusy && (groupTask==null||operation=="list");
    internal bool OtherScreen(TvPlacement tv)=>directory.Owner(tv)!=null;
    internal string SidebarScope(TvPlacement tv)=>tv==null?editing:directory.Owner(tv)??editing;
    internal string SidebarLabel(TvPlacement tv,bool compact){
        var id=SidebarScope(tv);
        return ScreenSidebar.Label(id,profile?.GroupNotes?.GetValueOrDefault(id),
            profile?.Codes?.GetValueOrDefault(id)??groups.FirstOrDefault(g=>g.Id==id)?.Code,compact);
    }
    internal void AppendDirectory(List<TvPlacement> rows)=>directory.Append(rows,host.LocationKey,editing,groups.Select(g=>g.Id));
    void ResetDirectory(string location){
        directory.Reset(location);directoryTask=null;directoryAt=0;
    }
    void SetEditor(string id,TvPlacement selected=null,string removed=null){
        if(id!=""&&!groups.Any(g=>g.Id==id))return;
        if(id!=editing){
            var existing=directory.Take(id);
            if(!EditingPrivate||EditingGroup!=null)
                directory.Replace(editing,host.RoomTvPlacements.Where(t=>t.Id!=removed&&!host.Drafts.Contains(t.Id)).ToArray());
            editing=profile.Editing=id;
            directoryTask=null;directoryAt=refreshAt=0;
            assignmentNote="";
            host.UseServer(root,true);
            if(selected!=null)foreach(var tv in existing)
                if(tv.Id!=selected.Id && tv.LocationKey==host.LocationKey)host.UpsertRoomTv(tv);
        }
        if(selected==null)return;
        host.UpsertRoomTv(selected);
        host.SelectTvForEditing(selected);
    }
    internal void FocusScreen(TvPlacement tv){
        var id=directory.Owner(tv);
        if(id==null||!CanFocusScreen||tv.LocationKey!=host.LocationKey)return;
        SetEditor(id,tv);
    }
    async Task<ScreenDirectory> ReadDirectory(string server,string token,string location,string[] ids){
        var result=new ScreenDirectory();
        result.Reset(location);
        foreach(string id in ids){
            string path=id==""?"":"groups/"+id+"/";
            try{
                using var r=await SendRoom(id==""?"":token,server+"/api/rooms/"+path+"batch/tvs",new[]{location}).ConfigureAwait(false);
                if(!r.IsSuccessStatusCode)continue;
                var rows=await r.Content.ReadFromJsonAsync<TvPlacement[]>().ConfigureAwait(false);
                if(rows!=null)result.Replace(id,rows);
            }catch(Exception e) when(e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or ObjectDisposedException){}
        }
        return result;
    }
    void FollowWatchIfEmpty(){
        if(EditingVisible||profile==null||key!=host.LocationKey||host.ConfirmedEmptyLocation!=key)return;
        if(ScreenDirectory.FollowWatchWhenEmpty(scope,all,editing,key,host.ConfirmedEmptyLocation,
            host.HasRoomTvsForCurrentLocation(),!CanFocusScreen||Transferring))
            SetEditor(scope);
    }
    void DirectoryTick(){
        if(directory.Location!=key)ResetDirectory(key);
        if(!host.EditingPlacement){editorOpen=false;return;}
        FollowWatchIfEmpty();
        if(key==""||!Secure||Transferring)return;
        if(!editorOpen){editorOpen=true;directoryAt=refreshAt=0;}
        if(directoryTask?.IsCompleted==true){
            if(directoryTask.IsCompletedSuccessfully)directory=directoryTask.Result;
            directoryTask=null;
        }
        if(directoryTask!=null||Now<directoryAt)return;
        directoryAt=Now+3000;
        var ids=ScreenDirectory.OtherScopes(editing,visibleScopes,groups.Select(g=>g.Id));
        directoryTask=ReadDirectory(root,profile.Secret,key,ids);
    }
}
