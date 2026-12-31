using System;
using Dalamud.Bindings.ImGui;

namespace XivMediaPlayer.Windows;

internal sealed class SeekFields {
    string minutes="0",seconds="00";
    bool invalid;
    internal void Reset(long position){
        minutes=(Math.Max(0,position)/60000).ToString();
        seconds=(Math.Max(0,position)/1000%60).ToString("00");
        invalid=false;
    }
    static float WidthOf(string value)=>ImGui.CalcTextSize(value).X+2*ImGui.GetStyle().FramePadding.X;
    internal static float Width=>WidthOf("00000")+WidthOf("00")+ImGui.CalcTextSize(":").X+3*ImGui.GetStyle().ItemSpacing.X+WidthOf("跳转");
    internal void Draw(long length,Action<long> seek){
        const ImGuiInputTextFlags flags=ImGuiInputTextFlags.EnterReturnsTrue|ImGuiInputTextFlags.AutoSelectAll|ImGuiInputTextFlags.CharsDecimal;
        ImGui.SetNextItemWidth(WidthOf("00000"));
        bool enter=ImGui.InputText("##seekMinutes",ref minutes,8,flags);
        bool hover=ImGui.IsItemHovered();
        if(ImGui.IsItemEdited())invalid=false;
        ImGui.SameLine();ImGui.TextUnformatted(":");ImGui.SameLine();
        ImGui.SetNextItemWidth(WidthOf("00"));
        enter|=ImGui.InputText("##seekSeconds",ref seconds,4,flags);
        hover|=ImGui.IsItemHovered();
        if(ImGui.IsItemEdited())invalid=false;
        ImGui.SameLine();
        if(ImGui.Button("跳转")||enter){
            invalid=!SeekTime.TryParse(minutes,seconds,length,out var target);
            if(!invalid){Reset(target);seek(target);}
        }
        if(invalid)ImGui.TextUnformatted("请输入有效时间，秒数为 0–59，且不能达到或超过视频时长。");
        else if(hover){
            ImGui.BeginTooltip();
            ImGui.TextUnformatted("分钟 : 秒　按回车跳转");
            ImGui.EndTooltip();
        }
    }
}
