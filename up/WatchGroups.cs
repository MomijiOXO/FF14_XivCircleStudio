using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;

namespace XivCircle;

[Serializable]
public class GroupProfile {
    public string Secret {get;set;}="";
    public string Selected {get;set;}="";
    public Dictionary<string,string> GroupNotes {get;set;}=new();
    public Dictionary<string,string> MemberNotes {get;set;}=new();
    public Dictionary<string,string> Codes {get;set;}=new();
    public string GroupLabel(string id)=>GroupNotes.GetValueOrDefault(id)??Codes.GetValueOrDefault(id)??("小组 · "+id[..8]);
    public string MemberLabel(string uid)=>MemberNotes.GetValueOrDefault(uid)??uid[..8];
    internal string Number()=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(Secret)))[..8].ToLowerInvariant();
}
internal record GroupMember(string Uid,string Nickname,int Rights);
internal record WatchGroup(string Id,string Name,bool Owner,int Rights,string Code,GroupMember[] Members);
internal record GroupList(WatchGroup[] Groups,string Selected,string Uid);

public partial class Controller {
    internal const int AddLink=1, Playback=2, CreateScreen=4, MoveScreen=8, Resize=16, DeleteScreen=32, Appearance=64;
    static readonly string[] PermissionLabels={"添加视频链接","控制播放及队列","新建屏幕","移动和旋转","调整大小","删除屏幕","修改外观"};
    WatchGroup[] groups=Array.Empty<WatchGroup>();
    GroupProfile profile;
    string scope="", groupNote="", invite="", submittedCode="", noteText="", target="", confirm="";
    int rights=127;
    Task<GroupList> groupTask;
    string operation="",memberId="";
    long refreshAt;
    bool groupOpen;
    WatchGroup Active=>groups.FirstOrDefault(g=>g.Id==scope);
    internal bool Private=>scope!="";
    internal bool Allowed(int flag)=>!Private||(rights&flag)!=0;
    internal string Category=>Private?Label(Active):"公开";
    string Label(WatchGroup g)=>g==null?"小组（等待验证）":profile.GroupLabel(g.Id)+(g.Owner?"（房主）":"");
    internal string ScopePath=>Private?"groups/"+scope+"/":"";
    internal string Secret=>Private?profile.Secret:"";
    bool Secure=>Uri.TryCreate(root,UriKind.Absolute,out var u)&&(u.Scheme=="https"||u.IsLoopback);

    void InitGroups(){
        memberId="";groupTask=null;groups=Array.Empty<WatchGroup>();
        invite=submittedCode=noteText=target=confirm=groupNote="";refreshAt=0;
        scope="";rights=127;profile=null;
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
        if(!string.IsNullOrEmpty(profile.Selected)&&Secure&&ValidId(profile.Selected)){
            scope=profile.Selected;rights=0;
        }
    }
    static bool ValidId(string id)=>id!=null&&id.Length==32&&id.All(Uri.IsHexDigit);
    void SwitchScope(string id){
        if(id!=""&&!ValidId(id))return;
        Change("");host.PrepareCircle();
        scope=profile.Selected=id;
        rights=Private?Active?.Rights??0:127;
        input=target=confirm="";dragging=false;
        host.UseServer(root,true);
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
        var list=await RequestGroups(new{action="list",id=selected},root,secret).ConfigureAwait(false);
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
    void GroupCommand(string action,string member="",int mask=0,string screen=""){
        if(groupTask!=null||!Connected||!Secure)return;
        operation=action;
        if(action=="list"){groupTask=RefreshGroups(root,profile.Secret,scope,new HashSet<string>(profile.Codes.Keys));return;}
        submittedCode=action=="join"?invite.Trim().ToUpperInvariant():"";
        if(action=="join"&&submittedCode.Length==0){groupNote="请输入小组码";return;}
        // The 0.3.9 endpoint requires both fields. Never send local display notes.
        groupTask=RequestGroups(new{action,id=scope,member,rights=mask,screen,target,location=key,
            code=submittedCode,name="小组",nickname=profile.Number()},root,profile.Secret);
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
                if(operation!="list"){
                    groupNote=operation switch{
                        "kick"=>"已移除成员并更换小组码","rotate"=>"小组码已更换","grant"=>"成员权限已更新",
                        "transfer"=>"已转移屏幕，播放列表仍留在原分类",_=>"小组信息已更新"};
                    confirm="";if(operation=="join")invite="";
                    if(operation is "create" or "join" or "leave" or "disband" or "transfer") SwitchScope(result.Selected);
                }else if(Private&&Active==null){
                    if(key!=""){Change("");host.PrepareCircle();host.UseServer(root,true);}
                    rights=0;groupNote="小组已解散或你已被移除，请重新选择观看分类。";
                }else if(Private)rights=Active.Rights;
                if(operation=="list"&&groupNote.StartsWith("无法读取"))groupNote="";
            }catch(HttpRequestException e){
                groupNote=e.StatusCode switch{
                    HttpStatusCode.Conflict=>operation=="create"?"每个身份最多创建 5 个小组":"目标分类的屏幕已满",
                    HttpStatusCode.Forbidden=>"没有权限，请刷新小组列表",
                    HttpStatusCode.NotFound=>operation=="join"?"小组码无效或已更换":"无法读取小组或屏幕，请检查服务器版本",
                    HttpStatusCode.BadRequest=>"请求无效，请检查小组码或刷新列表",
                    _=>"无法读取小组信息，请检查连接后刷新"};
            }catch{groupNote="无法读取小组信息，请确认服务器支持小组功能";}
        }
        if(groupTask==null&&Now>=refreshAt&&(Private||groupOpen||host.EditingPlacement))GroupCommand("list");
    }
    void DrawCategory(){
        ImGui.BeginDisabled(groupTask!=null);
        if(ImGui.BeginCombo("观看分类",Category)){
            if(ImGui.Selectable("公开",!Private)&&Private)SwitchScope("");
            foreach(var g in groups){
                ImGui.PushID(g.Id);
                if(ImGui.Selectable(Label(g),scope==g.Id)&&scope!=g.Id)SwitchScope(g.Id);
                NotePopup(profile.GroupNotes,g.Id,"小组");
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
    }
    internal void ScreenCategory(){
        if(!Connected||!Secure)return;
        DrawCategory();
        ImGui.TextUnformatted("新屏幕分享给："+Category);
        var tv=host.CurrentTvPlacement;
        if(tv!=null&&tv.LocationKey==key&&!host.Drafts.Contains(tv.Id)&&(!Private||Active?.Owner==true)
           &&(Private||groups.Any(x=>x.Owner))){
            ImGui.BeginDisabled(groupTask!=null);
            if(ImGui.BeginCombo("转移当前屏幕",target==""?"公开":Label(groups.FirstOrDefault(g=>g.Id==target)))){
                if(Private&&ImGui.Selectable("公开",target=="")){target="";confirm="";}
                foreach(var g in groups.Where(x=>x.Owner&&x.Id!=scope))
                    if(ImGui.Selectable(Label(g)+"##"+g.Id,target==g.Id)){target=g.Id;confirm="";}
                ImGui.EndCombo();
            }
            if(target!=scope){
                string action="transfer"+tv.Id+target;
                if(Confirm(action,target==""?"转为公开":"移动到该组"))GroupCommand("transfer",screen:tv.Id);
                ImGui.SameLine();ImGui.TextDisabled("只移动此屏幕，不复制队列");
            }
            ImGui.EndDisabled();
        }
        if(groupNote!="")ImGui.TextUnformatted(groupNote);
        if(Private&&!Allowed(MoveScreen|Resize|CreateScreen|DeleteScreen|Appearance))ImGui.TextDisabled("仅观看，屏幕权限由房主分配");
        ImGui.Separator();
    }
    bool Confirm(string id,string caption){
        if(confirm!=id){if(ImGui.SmallButton(caption+"##"+id))confirm=id;return false;}
        if(ImGui.SmallButton("确认"+caption+"##yes"+id)){confirm="";return true;}
        ImGui.SameLine();if(ImGui.SmallButton("取消##"+id))confirm="";
        return false;
    }
    void NotePopup(Dictionary<string,string> notes,string id,string type){
        if(!ImGui.BeginPopupContextItem("note_"+id))return;
        if(ImGui.IsWindowAppearing())noteText=notes.GetValueOrDefault(id)??"";
        ImGui.TextUnformatted(type+"备注 · 仅本机可见");
        bool enter=ImGui.InputText("##remark",ref noteText,97,ImGuiInputTextFlags.EnterReturnsTrue);
        string value=noteText.Trim();
        bool valid=value.Length<=32&&!value.Any(char.IsControl)&&!value.Contains('#')&&!value.Contains('%');
        if(!valid)ImGui.TextUnformatted("最多 32 个字符，不能包含 # 或 %");
        ImGui.BeginDisabled(!valid);
        bool save=ImGui.Button("保存");
        ImGui.EndDisabled();
        ImGui.SameLine();
        bool reset=ImGui.Button("恢复默认");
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
            if(!Connected){ImGui.TextWrapped("请在同看控制台点击「连接同看」。");return;}
            if(!Secure){ImGui.TextWrapped("小组需要 HTTPS 或本机回环地址。");return;}
            GroupPanel();
        }finally{ImGui.End();}
    }
    void GroupPanel(){
        ImGui.TextUnformatted("右键小组或成员可设置本机备注");
        if(memberId.Length>=8){
            ImGui.TextUnformatted("我 · "+profile.MemberLabel(memberId));
            NotePopup(profile.MemberNotes,memberId,"成员");
            ImGui.SameLine();
            if(ImGui.SmallButton("复制成员编号"))ImGui.SetClipboardText(memberId[..8]);
            if(profile.MemberNotes.ContainsKey(memberId))ImGui.TextDisabled("成员编号："+memberId[..8]);
        }
        ImGui.Separator();
        ImGui.BeginDisabled(groupTask!=null);
        int owned=groups.Count(x=>x.Owner);
        ImGui.BeginDisabled(owned>=5);
        if(ImGui.Button("创建小组"))GroupCommand("create");
        ImGui.EndDisabled();
        ImGui.SameLine();ImGui.TextUnformatted($"已创建 {owned}/5");
        ImGui.SameLine();if(ImGui.SmallButton("刷新"))GroupCommand("list");
        ImGui.SetNextItemWidth(190);
        ImGui.InputTextWithHint("##invite","输入小组码",ref invite,32,ImGuiInputTextFlags.Password);
        ImGui.SameLine();if(ImGui.Button("加入小组"))GroupCommand("join");
        ImGui.EndDisabled();
        if(groupNote!="")ImGui.TextUnformatted(groupNote);
        ImGui.Separator();
        DrawCategory();
        var g=Active;
        if(g==null)return;
        ImGui.TextUnformatted(Label(g));
        NotePopup(profile.GroupNotes,g.Id,"小组");
        ImGui.BeginDisabled(groupTask!=null);
        if(!g.Owner){
            if(!profile.Codes.ContainsKey(g.Id))ImGui.TextWrapped("旧版未保存此组的小组码，暂时显示编号。可直接备注，或输入当前小组码再次加入以更新显示。");
            else if(!profile.GroupNotes.ContainsKey(g.Id))ImGui.TextDisabled("显示加入时的小组码，换码后请向房主索取新码。");
            ImGui.TextWrapped("我的权限："+string.Join("、",new[]{"观看"}.Concat(PermissionLabels.Where((_,i)=>Allowed(1<<i)))));
            if(Confirm("leave","退出小组"))GroupCommand("leave");
        }else if(g.Code!=""){
            if(ImGui.Button("复制小组码"))ImGui.SetClipboardText(g.Code);
            ImGui.SameLine();
            if(Confirm("rotate","更换小组码"))GroupCommand("rotate");
            ImGui.TextUnformatted($"成员权限（{g.Members.Length}） · 移除成员会自动换码");
            foreach(var m in g.Members){
                ImGui.PushID(m.Uid);
                bool expanded=ImGui.TreeNode(profile.MemberLabel(m.Uid)+"###member");
                NotePopup(profile.MemberNotes,m.Uid,"成员");
                if(expanded){
                    ImGui.TextUnformatted("成员编号："+m.Uid[..8]);
                    for(int i=0;i<PermissionLabels.Length;i++){
                        int bit=1<<i;bool enabled=(m.Rights&bit)!=0;
                        if(ImGui.Checkbox(PermissionLabels[i],ref enabled))GroupCommand("grant",m.Uid,m.Rights^bit);
                    }
                    if(Confirm("kick"+m.Uid,"移除成员"))GroupCommand("kick",m.Uid);
                    ImGui.TreePop();
                }
                ImGui.PopID();
            }
            if(Confirm("disband"+g.Id,"解散并删除组内屏幕"))GroupCommand("disband");
        }
        ImGui.EndDisabled();
    }
}
