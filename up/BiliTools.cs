using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace XivCircle;
public partial class Controller {
    readonly BiliAccount account;
    bool importing;
    string cookiePath="";
    internal void DrawBiliTools(){
        var proxy=host.Config.FollowSystemProxy;
        ImGui.PushID("BiliTools");
        try{
            ImGui.TextUnformatted("登录状态："+account.Status);
            if(ImGui.Button(account.Busy?"取消登录":"扫码登录")){
                if(account.Busy)account.Stop();else account.Start("scan",proxy);
            }
            ImGui.SameLine();
            if(ImGui.Button("导入 Cookies"))importing=!importing;
            ImGui.SameLine();
            if(ImGui.Button("退出登录"))account.Logout();
            if(account.Matrix is {} qr){
                int cell=Math.Clamp((int)(ImGui.GetContentRegionAvail().X/qr.Length),2,5);
                var p=ImGui.GetCursorScreenPos();
                var draw=ImGui.GetWindowDrawList();
                var size=new Vector2(qr.Length*cell);
                draw.AddRectFilled(p,p+size,0xffffffff);
                for(int y=0;y<qr.Length;y++)
                    for(int x=0;x<qr.Length;x++)if(qr[y][x]){
                        var a=p+new Vector2(x*cell,y*cell);
                        draw.AddRectFilled(a,a+new Vector2(cell),0xff000000);
                    }
                ImGui.Dummy(size);
                if(ImGui.SmallButton("刷新二维码"))account.Start("scan",proxy);
            }
            if(importing){
                ImGui.TextWrapped("填写自己导出的 Netscape 格式 cookies.txt 本地路径，仅导入 B 站登录信息。");
                ImGui.InputText("文件路径",ref cookiePath,1024);
                if(ImGui.Button("确认导入")){
                    account.Start("import",proxy,cookiePath.Trim().Trim('"'));
                    cookiePath="";importing=false;
                }
            }
            ImGui.TextWrapped("凭据由当前 Windows 用户加密保存。退出仅清除同看的本机登录，不删除导入源文件。");
            if(account.Session!=null&&!account.Busy&&ImGui.SmallButton("检查登录状态"))account.Start("check",proxy);
            ImGui.Separator();
            int[] levels={360,480,720,1080},sizes={540,720,1080};
            int q=Array.IndexOf(levels,cfg.BiliHeight),r=Array.IndexOf(sizes,cfg.RenderHeight);
            bool save=false;
            if(ImGui.Combo("首选画质",ref q,new[]{"360P","480P","720P","1080P"},4)){cfg.BiliHeight=levels[q];save=true;}
            if(ImGui.Combo("视频渲染分辨率",ref r,new[]{"540P","720P","1080P"},3)){cfg.RenderHeight=sizes[r];save=true;}
            save|=ImGui.Checkbox("自动降级至可用画质",ref cfg.BiliFallback);
            save|=ImGui.Checkbox("优先使用高码率视频",ref cfg.BiliHigh);
            if(save)host.Config.Save();
            ImGui.TextWrapped("首选画质用于 B 站点播。渲染上限适用于同看所有视频，越高越消耗资源。");
            ImGui.TextUnformatted("当前解析画质："+(video?.SourceQuality??"未播放"));
            ImGui.TextUnformatted("当前渲染尺寸："+(video?.ActualWidth>0?$"{video.ActualWidth} × {video.ActualHeight}":"等待画面"));
            if(video!=null&&ImGui.Button("应用并重新加载本机视频")){warmed=null;Reload();}
        }finally{ImGui.PopID();}
    }
}
