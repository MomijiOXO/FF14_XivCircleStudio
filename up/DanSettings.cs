using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using XivMediaPlayer.Windows;

namespace XivCircle;

public partial class Controller {
    readonly DanOverlay dan=new();
    void DrawPlaybackButtons(State s){
        float gap=ImGui.GetStyle().ItemSpacing.X;
        float width=ImGui.CalcTextSize("全员重新准备").X+2*ImGui.GetStyle().FramePadding.X;
        float available=ImGui.GetContentRegionAvail().X;
        int cols=available>=6*width+5*gap?6:available>=4*width+3*gap?4:2;
        var size=new Vector2(width,ImGui.GetFrameHeight());
        bool play=Allowed(Playback);
        bool Button(int index,string label,bool enabled=true){
            if(index%cols!=0)ImGui.SameLine();
            ImGui.BeginDisabled(!enabled);
            bool pressed=ImGui.Button(label,size);
            ImGui.EndDisabled();
            return pressed;
        }
        if(Button(0,s.Phase=="paused"?"继续":"暂停",play))Enqueue(s.Phase=="paused"?"resume":"pause");
        if(Button(1,"下一条",play))Enqueue("next");
        if(Button(2,"弹幕设置"))ImGui.OpenPopup("弹幕设置##local");
        if(Button(3,"本机重同步")){
            if(video?.Ready!=true||video.End||LivePlayback)Load(s.Url);else manual=true;
        }
        if(Button(4,"全员重新准备",play))Enqueue("retry");
        if(Button(5,"提前播放",play&&s.CanEarly&&s.Phase=="loading"&&s.Ready>0))Enqueue("early");
        ImGui.SetNextWindowSize(new Vector2(ImGui.GetFontSize()*22,0),ImGuiCond.Appearing);
        if(!ImGui.BeginPopup("弹幕设置##local"))return;
        try{
            var o=cfg.Danmaku??=new();
            bool save=ImGui.Checkbox("显示弹幕",ref o.Enabled);
            ImGui.SameLine();ImGui.TextDisabled("仅本机 · B 站点播");
            ImGui.Separator();
            save|=ImGui.Checkbox("滚动",ref o.Scroll);
            ImGui.SameLine();save|=ImGui.Checkbox("顶部",ref o.Top);
            ImGui.SameLine();save|=ImGui.Checkbox("底部",ref o.Bottom);
            save|=ImGui.Checkbox("彩色弹幕",ref o.Colors);
            ImGui.SameLine();save|=ImGui.Checkbox("防止重叠",ref o.Avoid);
            void Percent(string label,ref int value,int min,int max){
                FineTune.Integer(label,ref value,min,max,out var done,out _);
                save|=done;
            }
            Percent("不透明度 %",ref o.Opacity,0,100);
            Percent("字体大小 %",ref o.Size,50,180);
            Percent("滚动速度 %",ref o.Speed,50,200);
            Percent("显示区域 %",ref o.Area,10,100);
            Percent("弹幕密度 %",ref o.Density,1,100);
            if(save)host.Config.Save();
            if(o.Enabled){
                ImGui.TextDisabled(LivePlayback?"直播暂不支持弹幕":dan.Status==""?"等待视频画面":dan.Status);
                if(dan.Status.Contains("失败")&&ImGui.Button("重试"))dan.Reset();
            }
        }finally{ImGui.EndPopup();}
    }
}
