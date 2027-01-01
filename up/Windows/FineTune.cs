using System;
using Dalamud.Bindings.ImGui;

namespace XivMediaPlayer.Windows;

internal static class FineTune {
    static long started, next;
    internal static float Step(float value,float delta,float min,float max) =>
        Math.Clamp((float)Math.Round((double)value+delta,5),min,max);

    internal static bool Repeat(long now,bool activated,bool held,ref long start,ref long due){
        if(activated){start=now;due=now+360;return true;}
        if(!held||now<due)return false;
        due=now+(now-start>=1400?36:90);
        return true;
    }
    static bool Arrow(string id,ImGuiDir direction,ref bool save,out bool held){
        ImGui.SameLine();
        ImGui.ArrowButton(id,direction);
        held=ImGui.IsItemActive();
        save|=ImGui.IsItemDeactivated();
        return Repeat(Environment.TickCount64,ImGui.IsItemActivated(),held,ref started,ref next);
    }
    static void Width(string label,float extra=0){
        float reserve=2*ImGui.GetFrameHeight()+3*ImGui.GetStyle().ItemSpacing.X+
            ImGui.CalcTextSize(label.Split("##")[0]).X;
        ImGui.SetNextItemWidth(Math.Max(40,ImGui.GetContentRegionAvail().X-reserve-extra));
    }
    internal static bool Number(string label,ref float value,float speed,float min,float max,string format,float step,ref bool save){
        ImGui.PushID(label);
        Width(label);
        bool changed=speed>0?ImGui.DragFloat(label,ref value,speed,min,max,format):ImGui.SliderFloat(label,ref value,min,max,format);
        save|=ImGui.IsItemDeactivatedAfterEdit();
        float before=value;
        if(Arrow("dec",ImGuiDir.Left,ref save,out _))value=Step(value,-step,min,max);
        if(Arrow("inc",ImGuiDir.Right,ref save,out _))value=Step(value,step,min,max);
        ImGui.PopID();
        return changed||before!=value;
    }
    internal static bool Integer(string label,ref int value,int min,int max,out bool save,out bool active,float extra=0,bool showTime=false){
        ImGui.PushID(label);
        Width(label,extra);
        var origin=ImGui.GetCursorScreenPos();
        float width=showTime?ImGui.CalcItemWidth():0;
        bool changed=showTime?ImGui.SliderInt(label,ref value,min,max,"",ImGuiSliderFlags.NoInput):ImGui.SliderInt(label,ref value,min,max);
        active=ImGui.IsItemActive();
        save=ImGui.IsItemDeactivatedAfterEdit();
        int before=value;
        if(Arrow("dec",ImGuiDir.Left,ref save,out bool left))value=Math.Max(min,value-1);
        if(Arrow("inc",ImGuiDir.Right,ref save,out bool right))value=Math.Min(max,value+1);
        active|=left||right;
        if(showTime){
            string time=SeekTime.Progress(value*1000L,max*1000L);
            var size=ImGui.CalcTextSize(time);
            var offset=new System.Numerics.Vector2((width-size.X)/2,(ImGui.GetFrameHeight()-size.Y)/2);
            ImGui.GetWindowDrawList().AddText(origin+offset,ImGui.GetColorU32(ImGuiCol.Text),time);
        }
        ImGui.PopID();
        return changed||before!=value;
    }
    static readonly int[] Angles={-90,-45,0,45,90};
    internal static bool AnglePresets(string axis,ref float value){
        bool changed=false;
        ImGui.PushID(axis);
        foreach(int angle in Angles){
            if(angle!=-90)ImGui.SameLine();
            if(ImGui.Button(angle+"°")){value=angle;changed=true;}
        }
        ImGui.PopID();
        return changed;
    }
}
