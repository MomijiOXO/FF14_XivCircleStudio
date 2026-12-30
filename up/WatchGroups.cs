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
    public string Nickname {get;set;}="";
}
internal record GroupMember(string Uid,string Nickname,int Rights);
internal record WatchGroup(string Id,string Name,bool Owner,int Rights,string Code,GroupMember[] Members);
internal record GroupList(WatchGroup[] Groups,string Selected,string Uid);

public partial class Controller {
    internal const int AddLink=1, Playback=2, CreateScreen=4, MoveScreen=8, Resize=16, DeleteScreen=32, Appearance=64;
    static readonly string[] PermissionLabels={"添加视频链接","控制播放及队列","新建屏幕","移动和旋转","调整大小","删除屏幕","修改外观"};
    WatchGroup[] groups=Array.Empty<WatchGroup>();
    GroupProfile profile;
    string scope="", groupNote="", invite="", nickname="", newGroup="", target="", confirm="";
    int rights=127;
    Task<GroupList> groupTask;
    string operation="",memberId="";
    long refreshAt;
    bool showCode;
    WatchGroup Active=>groups.FirstOrDefault(g=>g.Id==scope);
    internal bool Private=>scope!="";
    internal bool Allowed(int flag)=>!Private||(rights&flag)!=0;
    internal string Category=>Private?Label(Active):"公开";
    static string Label(WatchGroup g)=>g==null?"小组（等待验证）":g.Name+" · "+g.Id[..6]+(g.Owner?"（房主）":"");
    internal string ScopePath=>Private?"groups/"+scope+"/":"";
    internal string Secret=>Private?profile.Secret:"";
    bool Secure=>Uri.TryCreate(root,UriKind.Absolute,out var u)&&(u.Scheme=="https"||u.IsLoopback);

    void InitGroups(){
        memberId="";groupTask=null;groups=Array.Empty<WatchGroup>();
        invite=newGroup=target=confirm=groupNote="";showCode=false;refreshAt=0;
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
        nickname=profile.Nickname??"";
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
        input=target=confirm="";dragging=showCode=false;
        host.UseServer(root,true);
        refreshAt=0;
    }
    async Task<GroupList> RequestGroups(object payload){
        using var req=new HttpRequestMessage(HttpMethod.Post,root+"/api/rooms/groups"){Content=JsonContent.Create(payload)};
        req.Headers.Add("X-Circle-Key",profile.Secret);
        using var response=await http.SendAsync(req).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var result=await response.Content.ReadFromJsonAsync<GroupList>().ConfigureAwait(false);
        if(result?.Groups==null||result.Groups.Any(g=>g==null||!ValidId(g.Id)||g.Members==null||g.Name==null||g.Code==null||g.Members.Any(m=>m?.Uid==null||m.Uid.Length!=64||m.Nickname==null))||
           (result.Selected!=""&&!ValidId(result.Selected)))throw new FormatException();
        return result;
    }
    void GroupCommand(string action,string member="",int mask=0,string screen=""){
        if(groupTask!=null||!Connected||!Secure)return;
        if(action is "create" or "join"){
            if(string.IsNullOrWhiteSpace(nickname)){groupNote="请填写组内昵称";return;}
            profile.Nickname=nickname.Trim();host.Config.Save();
        }
        operation=action;
        groupTask=RequestGroups(new{action,id=scope,member,rights=mask,screen,target,location=key,
            code=invite.Trim(),name=newGroup.Trim(),nickname=nickname.Trim()});
    }
    void GroupTick(){
        if(!Connected||!Secure)return;
        if(groupTask?.IsCompleted==true){
            var task=groupTask;groupTask=null;refreshAt=Now+12000;
            try{
                var result=task.GetAwaiter().GetResult();
                memberId=result.Uid;groups=result.Groups;
                if(operation!="list"){
                    groupNote=operation switch{
                        "kick"=>"已移除成员并更换小组码","rotate"=>"小组码已更换","grant"=>"成员权限已更新",
                        "transfer"=>"已转移屏幕，播放列表仍留在原分类",_=>"小组信息已更新"};
                    confirm="";invite="";
                    if(operation=="create")newGroup="";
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
                    HttpStatusCode.BadRequest=>"请检查小组名称和昵称，不能含 # 或 %",
                    _=>"无法读取小组信息，请检查连接后刷新"};
            }catch{groupNote="无法读取小组信息，请确认服务器支持小组功能";}
        }
        if(groupTask==null&&Now>=refreshAt&&(Private||open||host.EditingPlacement))GroupCommand("list");
    }
    void DrawCategory(){
        ImGui.BeginDisabled(groupTask!=null);
        if(ImGui.BeginCombo("观看分类",Category)){
            if(ImGui.Selectable("公开",!Private)&&Private)SwitchScope("");
            foreach(var g in groups){
                ImGui.PushID(g.Id);
                if(ImGui.Selectable(Label(g),scope==g.Id)&&scope!=g.Id)SwitchScope(g.Id);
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
    void GroupPanel(){
        if(!Secure){ImGui.TextWrapped("仅公开区可用。小组需要 HTTPS 或本机回环地址。");return;}
        DrawCategory();
        if(groupNote!="")ImGui.TextUnformatted(groupNote);
        if(!ImGui.CollapsingHeader("小组管理"))return;
        ImGui.TextWrapped("每次观看一个分类。新成员默认仅观看。昵称仅供辨认，请核对成员编号。");
        ImGui.BeginDisabled(groupTask!=null);
        if(ImGui.Button("刷新小组和成员"))GroupCommand("list");
        ImGui.SameLine();ImGui.TextUnformatted($"已创建 {groups.Count(x=>x.Owner)}/5 · 共 {groups.Length} 组");
        if(memberId.Length>=8)ImGui.TextDisabled("我的成员编号："+memberId[..8]);
        ImGui.InputText("组内昵称",ref nickname,33);
        ImGui.InputText("小组名称",ref newGroup,33);
        ImGui.BeginDisabled(groups.Count(x=>x.Owner)>=5);
        if(ImGui.Button("创建小组"))GroupCommand("create");
        ImGui.EndDisabled();
        ImGui.InputText("小组码",ref invite,32,ImGuiInputTextFlags.Password);
        if(ImGui.Button("加入小组"))GroupCommand("join");
        var g=Active;
        if(g!=null){
            ImGui.Separator();ImGui.TextUnformatted(Label(g));
            if(!g.Owner){
                ImGui.TextWrapped("我的权限："+string.Join("、",new[]{"观看"}.Concat(PermissionLabels.Where((_,i)=>Allowed(1<<i)))));
                if(Confirm("leave","退出小组"))GroupCommand("leave");
            }else if(g.Code!=""){
                if(ImGui.Button("复制小组码"))ImGui.SetClipboardText(g.Code);
                ImGui.SameLine();ImGui.Checkbox("显示小组码",ref showCode);
                if(showCode)ImGui.TextUnformatted(g.Code);
                if(Confirm("rotate","更换小组码"))GroupCommand("rotate");
                ImGui.TextUnformatted($"成员权限（{g.Members.Length}） · 移除成员会自动换码");
                foreach(var m in g.Members){
                    ImGui.PushID(m.Uid);
                    if(ImGui.TreeNode(m.Nickname+" · "+m.Uid[..8])){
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
        }
        ImGui.EndDisabled();ImGui.Separator();
    }
}
