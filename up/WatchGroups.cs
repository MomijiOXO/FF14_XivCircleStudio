using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using XivMediaPlayer.Networking.Models;

namespace XivCircle;

[Serializable]
public class GroupProfile {
    public bool All {get;set;}
    public string Managed {get;set;}="";
    public string Secret {get;set;}="";
    public string Selected {get;set;}="";
    public string Editing {get;set;}="";
    public Dictionary<string,string> GroupNotes {get;set;}=new();
    public Dictionary<string,string> MemberNotes {get;set;}=new();
    public Dictionary<string,string> Codes {get;set;}=new();
    public string GroupLabel(string id)=>GroupNotes.GetValueOrDefault(id)??Codes.GetValueOrDefault(id)??("小组 · "+id[..8]);
    public bool GroupNoteTaken(string id,string value,IEnumerable<string> joined){
        value=value.Trim();
        return value.Length>0&&joined.Any(other=>other!=id&&GroupNotes.TryGetValue(other,out var note)
            &&string.Equals(note?.Trim(),value,StringComparison.OrdinalIgnoreCase));
    }
    public string MemberLabel(string uid)=>MemberNotes.GetValueOrDefault(uid)??uid[..8];
    internal string Number()=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(Secret)))[..8].ToLowerInvariant();
}
internal record GroupMember(string Uid,string Nickname,int Rights,string Number="",bool Owner=false);
internal record WatchGroup(string Id,string Name,bool Owner,int Rights,string Code,GroupMember[] Members);
internal record GroupList(WatchGroup[] Groups,string Selected,string Uid,string Number="",string[] Visible=null,int Version=0){
    [System.Text.Json.Serialization.JsonIgnore]
    internal TvPlacement Moved {get;init;}
}

public partial class Controller {
    internal const int AddLink=1, Playback=2, CreateScreen=4, MoveScreen=8, Resize=16, DeleteScreen=32, Appearance=64;
    static readonly string[] PermissionLabels={"添加视频链接","控制播放及队列","新建屏幕","移动和旋转","调整大小","删除屏幕","修改外观"};
    WatchGroup[] groups=Array.Empty<WatchGroup>();
    GroupProfile profile;
    string scope="", groupNote="", invite="", submittedCode="", noteText="", target="", confirm="";
    int rights=127;
    Task<GroupList> groupTask;
    internal bool Transferring=>groupTask!=null&&operation=="transfer";
    string transferLocation="",transferSource="",transferScreen="";
    string operation="",memberId="";
    long refreshAt;
    bool groupOpen,all;
    static readonly bool ShowAllScopes=false;
    string managed="",myNumber="",assignmentNote="";
    WatchGroup Managed=>groups.FirstOrDefault(g=>g.Id==managed);
    string[] visibleScopes=Array.Empty<string>();
    WatchGroup Active=>groups.FirstOrDefault(g=>g.Id==scope);
    internal bool Private=>scope!="";
    internal bool Allowed(int flag)=>!Private||(rights&flag)!=0;
    internal string Category=>Private?Label(Active):"公开";
    string Label(WatchGroup g)=>g==null?"小组（等待验证）":profile.GroupLabel(g.Id)+(g.Owner?"（房主）":"");
    internal string ScopePath=>Private?"groups/"+scope+"/":"";
    internal string Secret=>Private?profile.Secret:"";
    bool Secure=>Uri.TryCreate(root,UriKind.Absolute,out var u)&&(u.Scheme=="https"||u.IsLoopback);

    void InitGroups(){
        managed=myNumber=assignmentNote="";all=false;visibleScopes=Array.Empty<string>();
        memberId="";groupTask=null;groups=Array.Empty<WatchGroup>();
        invite=submittedCode=noteText=target=confirm=groupNote="";refreshAt=0;
        ResetDirectory("");
        editing=scope="";rights=127;profile=null;
        if(!Connected)return;
        cfg.Profiles??=new();
        var address=new Uri(root).AbsoluteUri.TrimEnd('/');
        if(!cfg.Profiles.TryGetValue(address,out profile)){
            profile=new GroupProfile();
            cfg.Profiles[address]=profile;
        }
        if(string.IsNullOrEmpty(profile.Secret)){
            profile.Secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            host.Config.Save();
        }
        profile.GroupNotes??=new();profile.MemberNotes??=new();profile.Codes??=new();
        managed=ValidId(profile.Managed)?profile.Managed:"";
        // Older profiles also store the last primary scope. Keep that selection, never start hidden players.
        if(!ShowAllScopes&&profile.All){profile.All=false;host.Config.Save();}
        all=ShowAllScopes&&Secure&&profile.All;
        if(!string.IsNullOrEmpty(profile.Selected)&&Secure&&ValidId(profile.Selected)){
            scope=profile.Selected;rights=0;
        }
        if(Secure&&ValidId(profile.Editing))editing=profile.Editing;
    }
    static bool ValidId(string id)=>id!=null&&id.Length==32&&id.All(Uri.IsHexDigit);
    void SwitchScope(string id,bool showAll=false){
        if(id!=""&&!ValidId(id))return;
        showAll&=ShowAllScopes;
        if(EditingVisible&&!ScreenDirectory.InWatch(id,showAll,editing))host.FinishVisiblePlacement();
        Change(key);host.PrepareCircle();
        all=profile.All=showAll;
        scope=profile.Selected=id;
        rights=Private?Active?.Rights??0:127;
        FollowWatchIfEmpty();
        dragging=false;
        host.Config.Save();
        refreshAt=0;
    }
    async Task<GroupList> RequestGroups(object payload,string root,string secret){
        using var req=new HttpRequestMessage(HttpMethod.Post,root+"/api/rooms/groups"){Content=JsonContent.Create(payload)};
        req.Headers.Add("X-Circle-Key",secret);
        using var response=await http.SendAsync(req).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var result=await response.Content.ReadFromJsonAsync<GroupList>().ConfigureAwait(false);
        if(result?.Groups==null||result.Uid?.Length!=64||!result.Uid.All(Uri.IsHexDigit)||result.Groups.Any(g=>g==null||!ValidId(g.Id)||g.Members==null||g.Name==null||g.Code==null||g.Members.Any(m=>m?.Uid==null||m.Uid.Length!=64||m.Nickname==null))||
           (result.Selected!=""&&!ValidId(result.Selected)))throw new FormatException();
        return result;
    }
    async Task<GroupList> RefreshGroups(string root,string secret,string selected,HashSet<string> known){
        var list=await RequestGroups(new{action="list",id=selected,version=4,location=key},root,secret).ConfigureAwait(false);
        // Older servers only return the invite for the selected group. Backfill owned groups once.
        foreach(var g in list.Groups.Where(g=>g.Owner&&g.Code==""&&!known.Contains(g.Id)).Take(5)){
            try{
                var detail=await RequestGroups(new{action="list",id=g.Id},root,secret).ConfigureAwait(false);
                var own=detail.Groups.FirstOrDefault(item=>item.Id==g.Id&&item.Owner);
                if(own!=null)list.Groups[Array.IndexOf(list.Groups,g)]=g with {Code=own.Code};
            }catch(HttpRequestException){break;}
        }
        return list;
    }
    async Task<GroupList> TransferAsync(object payload,string server,string secret,string destination,TvPlacement source){
        var path=destination==""?"":"groups/"+destination+"/";
        async Task<TvPlacement[]> Snapshot(){
            using var response=await SendRoom(destination==""?"":secret,server+"/api/rooms/"+path+"batch/tvs",new[]{source.LocationKey}).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<TvPlacement[]>().ConfigureAwait(false);
        }
        var before=await Snapshot().ConfigureAwait(false);
        if(before==null)throw new HttpRequestException("Cannot read destination screens");
        var result=await RequestGroups(payload,server,secret).ConfigureAwait(false);
        // A failed refresh cannot undo a committed move. Follow the destination and let normal polling recover.
        try{
            var after=await Snapshot().ConfigureAwait(false);
            return result with {Moved=ScreenTransfer.Find(source,before,after)};
        }catch(Exception e) when(e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException){
            return result;
        }
    }
    void GroupCommand(string action,string member="",int mask=0,string screen=""){
        if(groupTask!=null||!Connected||!Secure)return;
        if(action=="transfer"&&!EditingVisible)return;
        operation=action;if(action=="transfer")groupNote=assignmentNote="";
        if(action=="list"){groupTask=RefreshGroups(root,profile.Secret,managed,new HashSet<string>(profile.Codes.Keys));return;}
        submittedCode=action=="join"?invite.Trim().ToUpperInvariant():"";
        if(action=="join"&&submittedCode.Length==0){groupNote="请输入小组码";return;}
        // The 0.3.9 endpoint requires both fields. Never send local display notes.
        var payload=new{action,id=action=="transfer"?editing:managed,member,rights=mask,screen,target,location=key,
            code=submittedCode,name="小组",nickname=profile.Number()};
        if(action=="transfer"){
            transferSource=editing;transferLocation=key;transferScreen=screen;
            groupTask=TransferAsync(payload,root,profile.Secret,target,XivMediaPlayer.Plugin.CopyTvPlacementForSync(host.CurrentTvPlacement));
        }else groupTask=RequestGroups(payload,root,profile.Secret);
    }
    void CacheCodes(GroupList result){
        bool changed=false;
        var ids=new HashSet<string>();
        foreach(var g in result.Groups){
            ids.Add(g.Id);
            string code=g.Code;
            if(code==""&&operation=="join"&&g.Id==result.Selected)code=submittedCode;
            if(code.Length!=12||!code.All(char.IsAsciiLetterOrDigit)||profile.Codes.GetValueOrDefault(g.Id)==code)continue;
            profile.Codes[g.Id]=code;changed=true;
        }
        foreach(var id in profile.Codes.Keys.Where(k=>!ids.Contains(k)).ToArray())changed|=profile.Codes.Remove(id);
        if(changed)host.Config.Save();
    }
    void GroupTick(){
        if(!Connected||!Secure)return;
        if(groupTask?.IsCompleted==true){
            var task=groupTask;groupTask=null;refreshAt=Now+12000;
            try{
                var result=task.GetAwaiter().GetResult();
                memberId=result.Uid;groups=result.Groups;CacheCodes(result);
                if(operation=="list"){
                    myNumber=result.Number is {Length:8}?result.Number:memberId[..8];
                    var nextVisible=result.Visible??Array.Empty<string>();
                    if(!visibleScopes.SequenceEqual(nextVisible))directoryAt=0;
                    visibleScopes=nextVisible;
                    if(all||host.EditingPlacement)refreshAt=Now+3000;
                    if(groupNote.StartsWith("无法读取"))groupNote="";
                    if(result.Version<4)groupNote="服务器需更新至 0.4.0 才支持跨组屏幕列表与完整名单";
                }else{
                    refreshAt=0;
                    if(operation=="transfer"){
                        if(editing==transferSource && host.LocationKey==transferLocation && key==transferLocation
                           && result.Selected==target && (target==""||groups.Any(g=>g.Id==target))){
                            SetEditor(result.Selected,result.Moved,transferScreen);
                            if(result.Moved!=null){
                                assignmentNote="屏幕归属已更新，播放列表保留在原处";
                            }else assignmentNote="归属已更新，请在目标范围确认屏幕。";
                        }
                    }else groupNote=operation switch{
                        "remove"=>"已移除成员，对方可凭原小组码重新加入","grant"=>"成员权限已更新",_=>"小组信息已更新"};
                    confirm="";if(operation=="join")invite="";
                    if(operation is "create" or "join")managed=result.Selected;
                }
                if(Managed==null)managed=groups.FirstOrDefault()?.Id??"";
                if(profile.Managed!=managed){profile.Managed=managed;host.Config.Save();refreshAt=0;}
                if(EditingPrivate&&EditingGroup==null)SetEditor("");
                if(Private&&Active==null){
                    SwitchScope("",all);
                    rights=Private?0:127;groupNote="小组已解散或你已被移除";
                }else if(Private)rights=Active.Rights;
            }catch(HttpRequestException e){
                groupNote=e.StatusCode switch{
                    HttpStatusCode.Conflict=>operation=="create"?"每个身份最多创建 5 个小组":"目标分类的屏幕已满",
                    HttpStatusCode.Forbidden=>"没有权限，请刷新小组列表",
                    HttpStatusCode.NotFound=>operation=="join"?"小组码无效":"无法读取小组或屏幕，请检查服务器版本",
                    HttpStatusCode.BadRequest=>operation=="remove"?"请先将同看服务器升级到 0.4.2":"请求无效，请检查小组码或刷新列表",
                    _=>"无法读取小组信息，请检查连接后刷新"};
            }catch{groupNote="无法读取小组信息，请确认服务器支持小组功能";}
        }
        if(operation=="transfer"&&refreshAt>Now&&groupNote!="")assignmentNote=groupNote;
        if(groupTask==null&&Now>=refreshAt&&(open||all||Private||EditingPrivate||groupOpen||host.EditingPlacement))GroupCommand("list");
    }
    void DrawWatching(){
        if(Secure)ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("正在观看");ImGui.SameLine();
        if(!Secure){ImGui.TextUnformatted("公开");return;}
        ImGui.BeginDisabled(groupTask!=null&&operation!="list");
        if(ImGui.BeginCombo("##watch",all?"全部":Category)){
            if(ShowAllScopes&&ImGui.Selectable("全部",all)&&!all)SwitchScope(Active==null?"":scope,true);
            if(ImGui.Selectable("公开",!Private&&!all)&&(Private||all))SwitchScope("");
            foreach(var g in groups)
                if(ImGui.Selectable(Label(g)+"##watch"+g.Id,!all&&scope==g.Id)&&(scope!=g.Id||all))SwitchScope(g.Id);
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
        if(groupNote!=""&&(Private&&Active==null||groupNote.StartsWith("服务器需")))ImGui.TextUnformatted(groupNote);
        if(all)DrawFocus();
    }
    internal void ScreenCategory(){
        if(!Connected||!Secure)return;
        var tv=host.CurrentTvPlacement;
        bool editable=EditingVisible&&tv!=null&&tv.LocationKey==key&&key==host.LocationKey&&!host.PlacementBusy&&!host.Drafts.Contains(tv.Id)&&(!EditingPrivate||EditingGroup?.Owner==true);
        ImGui.TextUnformatted("屏幕归属");ImGui.SameLine();
        ImGui.BeginDisabled(!editable||groupTask!=null);
        if(ImGui.BeginCombo("##assignment",tv==null?"未选择屏幕":EditingLabel)){
            if(ImGui.Selectable("公开",!EditingPrivate)&&EditingPrivate){target="";GroupCommand("transfer",screen:tv.Id);}
            foreach(var g in groups.Where(x=>x.Owner))
                if(ImGui.Selectable(Label(g)+"##assign"+g.Id,g.Id==editing)&&g.Id!=editing){target=g.Id;GroupCommand("transfer",screen:tv.Id);}
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
        if(host.PlacementBusy)ImGui.TextDisabled("正在保存屏幕位置，请稍候…");
        ImGui.TextDisabled("仅房主可修改小组归属。播放列表留在原处。");
        if(assignmentNote!="")ImGui.TextUnformatted(assignmentNote);
        ImGui.Separator();
    }
    static float GroupButtonWidth=>ImGui.CalcTextSize("创建小组").X+2*ImGui.GetStyle().FramePadding.X;
    static bool GroupButton(string label)=>ImGui.Button(label,new System.Numerics.Vector2(GroupButtonWidth,ImGui.GetFrameHeight()));
    static void NextGroupButton(){
        if(ImGui.GetContentRegionAvail().X+ImGui.GetCursorScreenPos().X-ImGui.GetItemRectMax().X+0.5f
           >=GroupButtonWidth+ImGui.GetStyle().ItemSpacing.X)ImGui.SameLine();
    }
    bool Confirm(string id,string caption,string warning=""){
        if(confirm!=id){if(GroupButton(caption+"##"+id))confirm=id;return false;}
        if(warning!="")ImGui.TextWrapped(warning);
        if(GroupButton("确认##yes"+id)){confirm="";return true;}
        NextGroupButton();if(GroupButton("取消##"+id))confirm="";
        return false;
    }
    void NotePopup(Dictionary<string,string> notes,string id,string type){
        NextGroupButton();
        if(GroupButton("备注##"+id))ImGui.OpenPopup("note_"+id);
        if(!ImGui.BeginPopup("note_"+id))return;
        if(ImGui.IsWindowAppearing())noteText=notes.GetValueOrDefault(id)??"";
        ImGui.TextUnformatted(type+"备注 · 仅本机可见");
        bool enter=ImGui.InputText("##remark",ref noteText,97,ImGuiInputTextFlags.EnterReturnsTrue);
        string value=noteText.Trim();
        bool valid=value.Length<=32&&!value.Any(char.IsControl)&&!value.Contains('#')&&!value.Contains('%');
        if(!valid)ImGui.TextUnformatted("最多 32 个字符，不能包含 # 或 %");
        else if(ReferenceEquals(notes,profile.GroupNotes)&&profile.GroupNoteTaken(id,value,groups.Select(g=>g.Id))){
            valid=false;
            ImGui.TextUnformatted("其他小组已使用此备注，请换一个名称。");
        }
        ImGui.BeginDisabled(!valid);
        bool save=GroupButton("保存");
        ImGui.EndDisabled();
        ImGui.SameLine();
        bool reset=GroupButton("恢复默认");
        if(reset||(valid&&(enter||save))){
            if(reset||value=="")notes.Remove(id);else notes[id]=value;
            host.Config.Save();
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }
    void DrawGroups(){
        ImGui.SetNextWindowSize(new System.Numerics.Vector2(440,480),ImGuiCond.FirstUseEver);
        bool visible=ImGui.Begin("小组###circleGroups",ref groupOpen);
        try{
            if(!visible)return;
            if(!Connected){ImGui.TextWrapped("请在播放器设置 → 高级 → 服务器同步中检查地址。");return;}
            if(!Secure){ImGui.TextWrapped("小组需要 HTTPS 或本机回环地址。");return;}
            GroupPanel();
        }finally{ImGui.End();}
    }
    void GroupPanel(){
        if(myNumber.Length>0){
            ImGui.TextUnformatted("我的编号："+myNumber);
            NextGroupButton();
            if(GroupButton("复制编号"))ImGui.SetClipboardText(myNumber);
        }
        ImGui.Separator();
        ImGui.BeginDisabled(groupTask!=null);
        int owned=groups.Count(x=>x.Owner);
        ImGui.BeginDisabled(owned>=5);
        if(GroupButton("创建小组"))GroupCommand("create");
        ImGui.EndDisabled();
        ImGui.SameLine();ImGui.TextUnformatted($"已创建 {owned}/5");
        NextGroupButton();if(GroupButton("刷新"))GroupCommand("list");
        ImGui.SetNextItemWidth(Math.Max(70,ImGui.GetContentRegionAvail().X-GroupButtonWidth-ImGui.GetStyle().ItemSpacing.X));
        ImGui.InputTextWithHint("##invite","输入小组码",ref invite,32,ImGuiInputTextFlags.Password);
        NextGroupButton();if(GroupButton("加入小组"))GroupCommand("join");
        ImGui.EndDisabled();
        if(groupNote!="")ImGui.TextUnformatted(groupNote);
        ImGui.Separator();
        var g=Managed;
        ImGui.TextUnformatted("小组");ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Max(70,ImGui.GetContentRegionAvail().X-GroupButtonWidth-ImGui.GetStyle().ItemSpacing.X));
        ImGui.BeginDisabled(groupTask!=null);
        if(ImGui.BeginCombo("##managed",g==null?"暂无小组":Label(g))){
            foreach(var row in groups){
                if(ImGui.Selectable(Label(row)+"##manage"+row.Id,row==g)&&row!=g){
                    managed=profile.Managed=row.Id;host.Config.Save();refreshAt=0;confirm="";groupNote="";
                }
            }
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
        if(g==null||g!=Managed)return;
        NotePopup(profile.GroupNotes,g.Id,"小组");
        if(profile.Codes.TryGetValue(g.Id,out var code)){
            ImGui.TextUnformatted("小组码："+code);NextGroupButton();
            if(GroupButton("复制组码"))ImGui.SetClipboardText(code);
        }
        if(!g.Owner)ImGui.TextWrapped("我的权限："+string.Join("、",new[]{"观看"}.Concat(PermissionLabels.Where((_,i)=>(g.Rights&(1<<i))!=0))));
        ImGui.TextUnformatted($"组内成员（{g.Members.Length}）");
        foreach(var m in g.Members){
            ImGui.PushID(m.Uid);
            string number=m.Number is {Length:8}?m.Number:m.Uid[..8];
            bool self=m.Uid==memberId;
            string label=(self?number:profile.MemberNotes.GetValueOrDefault(m.Uid)??number)+(m.Owner?"（房主）":"")+(self?"（我）":"");
            bool expanded=ImGui.TreeNodeEx(label+"###member",ImGuiTreeNodeFlags.NoTreePushOnOpen);
            if(!self)NotePopup(profile.MemberNotes,m.Uid,"成员");
            if(expanded){
                ImGui.TextUnformatted("成员编号："+number);NextGroupButton();
                if(GroupButton("复制"))ImGui.SetClipboardText(number);
                if(g.Owner&&!self){
                    ImGui.BeginDisabled(groupTask!=null);
                    for(int i=0;i<PermissionLabels.Length;i++){
                        int bit=1<<i;bool enabled=(m.Rights&bit)!=0;
                        if(ImGui.Checkbox(PermissionLabels[i],ref enabled))GroupCommand("grant",m.Uid,m.Rights^bit);
                    }
                    if(Confirm("remove"+g.Id+m.Uid,"移除成员","移除后可凭原小组码重新加入，权限重置为仅观看。"))GroupCommand("remove",m.Uid);
                    ImGui.EndDisabled();
                }
            }
            ImGui.PopID();
        }
        ImGui.BeginDisabled(groupTask!=null);
        if(g.Owner){
            if(Confirm("disband"+g.Id,"解散小组","解散后将删除组内所有屏幕，是否继续？"))GroupCommand("disband");
        }else if(Confirm("leave"+g.Id,"退出小组"))GroupCommand("leave");
        ImGui.EndDisabled();
    }
}
