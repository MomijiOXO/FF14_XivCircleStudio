using System;
using System.Numerics;

namespace XivMediaPlayer.Windows;

internal static class FloatLayout {
    internal const int MaxTransparency=90;
    internal static uint Tint(uint color,int transparency){
        uint opacity=(uint)(100-Math.Clamp(transparency,0,MaxTransparency));
        uint alpha=((color>>24)*opacity+50)/100;
        return (color&0x00ffffffu)|(alpha<<24);
    }
    internal static (float Top,float VideoOffset,float BarOffset) PlaceBar(float screen,float top,float height,float bar){
        if(top+height+bar<=screen)return (top,0,height);
        if(top>=bar)return (top-bar,bar,0);
        return (Math.Max(0,screen-height-bar),0,height);
    }
    internal static int Buttons(float width,float button,float gap)=>
        Math.Clamp((int)((width+gap)/(button+gap)),1,9);
    internal static (Vector2 Pos,Vector2 Size) Fit(Vector2 screen,float x,float y,float width,float aspect){
        if(!float.IsFinite(aspect)||aspect<=0)aspect=16f/9;
        float limit=Math.Min(screen.X,screen.Y*aspect);
        width=Math.Clamp(float.IsFinite(width)?width:480,Math.Min(160,limit),limit);
        var size=new Vector2(width,width/aspect);
        var pos=new Vector2(float.IsFinite(x)?x:32,float.IsFinite(y)?y:72);
        return (Vector2.Clamp(pos,Vector2.Zero,Vector2.Max(Vector2.Zero,screen-size)),size);
    }
}
