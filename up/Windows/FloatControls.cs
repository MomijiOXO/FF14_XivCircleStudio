using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using XivMediaPlayer.Networking.Models;
using XivCircle;

namespace XivMediaPlayer.Windows;

internal sealed partial class VideoWindow {
    string soundId;
    int progress;
    bool scrubbing;
    bool showTransparency;
    string progressUrl,progressRoom;
    int progressGeneration,controlId;
    void DrawBar(Vector2 top,float width,float height,List<TvPlacement> screens,string context){
        string room=_plugin.Shared?_plugin.Circle.AudioKey:_plugin.Config.ServerUrl;
        int generation=_plugin.Shared?_plugin.Circle.PlaybackGeneration:0;
        string url=_plugin.LastStreamURL??"";
        // Retire active sliders and menus if a video or its playback scope changes.
        if(progressRoom!=room||progressGeneration!=generation||progressUrl!=url){
            scrubbing=false;progressRoom=room;progressGeneration=generation;progressUrl=url;
            controlId++;
        }
        ImGui.PushID(controlId);
        try{DrawBarItems(top,width,height,screens,context);}
        finally{ImGui.PopID();}
    }
    static readonly string[] labels={"暂停","粘贴","下一条","静音","列表","快退","快进","复制","刷新","上一条","停止并清空"};
    void DrawBarItems(Vector2 top,float width,float height,List<TvPlacement> screens,string context){
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(top,top+new Vector2(width,height),0xf025201b);
        var circle=_plugin.Circle;
        bool shared=_plugin.Shared;
        bool control=!shared||circle.Allowed(Controller.Playback);
        bool add=!shared||circle.Allowed(Controller.AddLink);
        bool separate=context!=""&&screens.Count>0;
        if(separate&&!screens.Any(x=>x.Id==soundId))soundId=screens[0].Id;
        string id=separate?soundId:null;
        int level=_plugin.FloatVolume(context,id);
        string url=_plugin.LastStreamURL??"";
        long duration=_plugin.GetPlaybackDurationMs();
        bool seek=shared?circle.CanSeekTime:duration>0&&!_plugin.BlocksYouTubeUserSeek();
        float frame=ImGui.GetFrameHeight(),gap=4;
        width-=8;
        var pos=top+new Vector2(4,4);
        float button=ImGui.CalcTextSize("下一条").X+2*ImGui.GetStyle().FramePadding.X;
        bool volumeInline=width>=button*4+100;
        float volumeWidth=volumeInline?Math.Min(116,width*0.3f):0;
        float sliderWidth=width-(volumeInline?volumeWidth+gap:0);
        ImGui.SetCursorScreenPos(pos);
        if(!scrubbing)progress=(int)(Math.Clamp(shared?circle.Position:_mediaManager?.ActiveStream?.Time??0,0,Math.Max(0,duration))/1000);
        int max=(int)Math.Max(0,duration/1000);
        ImGui.BeginDisabled(!seek);
        ImGui.SetNextItemWidth(sliderWidth);
        ImGui.SliderInt("##floatSeek",ref progress,0,Math.Max(1,max),"",ImGuiSliderFlags.NoInput);
        scrubbing=ImGui.IsItemActive();
        if(seek&&ImGui.IsItemDeactivatedAfterEdit())_plugin.SeekToMs(progress*1000L);
        ImGui.EndDisabled();
        string time=duration>0?SeekTime.Progress(progress*1000L,duration):url==""?"等待播放":"--:-- / --:--";
        var measured=ImGui.CalcTextSize(time);
        draw.AddText(pos+(new Vector2(sliderWidth,frame)-measured)*0.5f,0xffffffff,time);
        void Volume(float w){
            ImGui.SetNextItemWidth(w);
            if(ImGui.SliderInt("##floatVolume",ref level,0,100,"%d%%",ImGuiSliderFlags.NoInput))
                _plugin.AdjustScreenSound(context,id,level,false);
            if(ImGui.IsItemHovered())ImGui.SetTooltip(id==null?"本机音量":$"屏幕 {screens.FindIndex(x=>x.Id==id)+1} 本机音量");
        }
        if(volumeInline){
            ImGui.SetCursorScreenPos(pos+new Vector2(sliderWidth+gap,0));
            Volume(volumeWidth);
        }
        // Reloading can dispose the texture used in this frame. Defer until after drawing.
        void AfterDraw(Action action){
            string room=progressRoom;
            int generation=progressGeneration;
            _plugin.RunOnFrameworkThread(()=>{
                if(shared!=_plugin.Shared||url!=(_plugin.LastStreamURL??""))return;
                if(shared?(room!=circle.AudioKey||generation!=circle.PlaybackGeneration):room!=_plugin.Config.ServerUrl)return;
                action();
            });
        }
        void Submit(string text)=>AfterDraw(()=>_plugin.FloatSubmit(text));
        void ActionButton(int i,float w){
            bool enabled=i switch{
                1=>add,3 or 4=>true,5 or 6=>seek,7 or 8=>url!="",
                9=>control&&add&&url!="",_=>control&&url!=""
            };
            string name=i switch{0 when _plugin.IsIntentionallyPaused=>"继续",3 when level==0=>"取消静音",_=>labels[i]};
            if(i==3&&level==0&&w<button*1.2f)name="恢复";
            ImGui.BeginDisabled(!enabled);
            bool hit=ImGui.Button(name+"###float"+i,new Vector2(w,frame));
            ImGui.EndDisabled();
            if(!hit)return;
            switch(i){
                case 0:_plugin.TogglePlayPause();break;
                case 1:Submit(ImGui.GetClipboardText());break;
                case 2:_plugin.PlayNext();break;
                case 3:_plugin.AdjustScreenSound(context,id,0,true);break;
                case 4:ImGui.OpenPopup("##floatList");break;
                case 5:_plugin.SeekRelative(-_plugin.Config.SeekIncrementSeconds);break;
                case 6:_plugin.SeekRelative(_plugin.Config.SeekIncrementSeconds);break;
                case 7:ImGui.SetClipboardText(url);break;
                case 8:AfterDraw(_plugin.RefreshCurrentMedia);break;
                case 9:AfterDraw(_plugin.PlayPrevious);break;
                case 10:AfterDraw(_plugin.Stop);break;
            }
        }
        int slots=FloatLayout.Buttons(width,button,gap);
        float cell=(width-gap*(slots-1))/slots;
        for(int i=0;i<slots;i++){
            ImGui.SetCursorScreenPos(pos+new Vector2(i*(cell+gap),frame+gap));
            if(i<slots-1)ActionButton(i,cell);
            else if(ImGui.Button("更多",new Vector2(cell,frame)))ImGui.OpenPopup("##floatMore");
        }
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,new Vector2(8));
        try{
            if(ImGui.BeginPopup("##floatMore")){
                try{
                    if(separate&&screens.Count>1&&ImGui.BeginCombo("音量目标","屏幕 "+(screens.FindIndex(x=>x.Id==id)+1))){
                        for(int j=0;j<screens.Count;j++)
                            if(ImGui.Selectable("屏幕 "+(j+1),screens[j].Id==id))soundId=screens[j].Id;
                        ImGui.EndCombo();
                    }
                    if(!volumeInline)Volume(190);
                    var config=_plugin.Config;
                    if(ImGui.Button($"透明度  {config.FloatTransparency}%###floatTransparency",new Vector2(190,frame)))
                        showTransparency=!showTransparency;
                    if(showTransparency){
                        bool save=false;
                        float percent=config.FloatTransparency;
                        if(FineTune.Number("##floatAlpha",ref percent,0,0,FloatLayout.MaxTransparency,"%.0f%%",1,ref save))
                            config.FloatTransparency=Math.Clamp((int)Math.Round(percent),0,FloatLayout.MaxTransparency);
                        if(save)config.Save();
                    }
                    for(int i=slots-1;i<labels.Length;i++){
                        if(i!=4)ActionButton(i,190);
                    }
                    if(!shared){
                        bool loop=_plugin.Config.LoopEnabled,shuffle=_plugin.Config.ShuffleEnabled;
                        if(ImGui.Checkbox("循环",ref loop)){_plugin.Config.LoopEnabled=loop;_plugin.Config.Save();}
                        if(ImGui.Checkbox("随机",ref shuffle)){_plugin.Config.ShuffleEnabled=shuffle;_plugin.Config.Save();}
                    }
                    if(slots<=5)DrawList(control,add,Submit);
                    if(ImGui.Button("关闭浮窗",new Vector2(190,frame))){ImGui.CloseCurrentPopup();IsOpen=false;}
                }finally{ImGui.EndPopup();}
            }
            if(ImGui.BeginPopup("##floatList")){
                try{DrawList(control,add,Submit);}finally{ImGui.EndPopup();}
            }
        }finally{ImGui.PopStyleVar();}
    }

    void DrawList(bool control,bool add,Action<string> submit){
        var queue=_plugin.FloatQueue();
        ImGui.TextUnformatted($"待播列表 ({queue.Length})");
        ImGui.BeginDisabled(!control||queue.Length==0);
        ImGui.SameLine();
        if(ImGui.SmallButton("清空待播"))_plugin.FloatRemove(null);
        ImGui.EndDisabled();
        if(ImGui.BeginChild("##floatItems",new Vector2(Math.Min(390,ImGui.GetMainViewport().Size.X-40),190))){
            int i=0;
            foreach(string url in queue){
                ImGui.PushID(++i);
                ImGui.BeginDisabled(!control);
                if(_plugin.Shared&&_plugin.Circle.CanPlayQueued){
                    if(ImGui.SmallButton("立即播放"))_plugin.Circle.Control("playNow",url);
                    ImGui.SameLine();
                }
                if(ImGui.SmallButton("移除"))_plugin.FloatRemove(url);
                ImGui.EndDisabled();
                ImGui.SameLine();VideoTitles.DrawLabel($"{i}. {_plugin.DisplayTitle(url)}");
                ImGui.PopID();
            }
            ImGui.Separator();
            ImGui.TextDisabled("观看历史");
            foreach(var item in _plugin.Config.WatchHistory.Values.Where(x=>x!=null&&!string.IsNullOrEmpty(x.Url)).OrderByDescending(x=>x.LastPlayed).Take(30)){
                ImGui.PushID(++i);
                ImGui.BeginDisabled(!add);
                if(ImGui.SmallButton(_plugin.Shared?"加入待播":"播放"))submit(item.Url);
                ImGui.EndDisabled();
                ImGui.SameLine();VideoTitles.DrawLabel(VideoTitles.HistoryLabel(item.Url,item.Title));
                ImGui.PopID();
            }
        }
        ImGui.EndChild();
    }
}
