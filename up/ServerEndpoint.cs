using System;
using System.Linq;
using Dalamud.Bindings.ImGui;

namespace XivCircle;

internal static class ServerEndpoint {
    internal const string Default="https://42.193.113.226";
    static readonly string DefaultHost=new Uri(Default).Host;
    internal static string HideDefault(string text)=>text.Replace(DefaultHost,"默认服务器");
    internal static string Display(string value){
        var url=Resolve(value);
        return url==Default?"":url??value;
    }
    internal static string Resolve(string value){
        var raw=value?.Trim();
        if(string.IsNullOrEmpty(raw))return Default;
        if(raw.Length>2048||raw.Any(char.IsWhiteSpace)||raw.Any(char.IsControl)
            ||raw.IndexOfAny(new[]{'\\','?','#','@'})>=0)return null;
        if(!raw.Contains("://"))raw="https://"+raw;
        if(!Uri.TryCreate(raw,UriKind.Absolute,out var u)||u.Scheme is not ("http" or "https")
            ||u.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)
            ||u.Port<1||u.UserInfo!="")return null;
        return u.AbsoluteUri.TrimEnd('/');
    }
}

public partial class Controller {
    string addressWarning="";
    internal static string ResumeAddress(Settings settings)=>ServerEndpoint.Resolve(settings?.Server)??"";
    internal void DrawServerAddress(){
        ImGui.SetNextItemWidth(-1);
        bool submit=ImGui.InputTextWithHint("##circleServer","留空使用默认服务器",ref address,2049,ImGuiInputTextFlags.EnterReturnsTrue);
        if(submit||ImGui.IsItemDeactivatedAfterEdit())ApplyServerAddress();
        ImGui.TextWrapped("可填 IP、域名或完整地址，支持端口，默认使用 HTTPS。按回车或移开焦点后生效。");
        if(addressWarning!="")ImGui.TextWrapped(addressWarning);
        else if(!Connected)ImGui.TextDisabled("未连接，请检查地址或清空恢复默认。");
        else ImGui.TextDisabled(root==ServerEndpoint.Default?"当前使用默认服务器":"当前使用自定义服务器");
    }
    void ApplyServerAddress(){
        var next=ServerEndpoint.Resolve(address);
        if(next==null){
            addressWarning="地址无效，未切换服务器。请检查协议、主机和端口。";
            return;
        }
        addressWarning="";
        address=next==ServerEndpoint.Default?"":next;
        if(root==next)return;
        // Leave using the original server's group identity before changing profiles.
        Change("");
        host.PrepareCircle();
        cfg.Server=address;
        cfg.ResumeMode="circle";
        root=next;
        host.Config.ServerUrl=next;
        InitGroups();
        host.UseServer(next,true);
    }
}
