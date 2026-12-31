using System;

namespace XivCircle;

internal static class ScreenSidebar {
    internal static float Width(float requested,float available){
        // Reserve room for the editor, even if a previously wide window has shrunk.
        float max=Math.Max(1,available-Math.Min(268,available*0.62f));
        return Math.Clamp(float.IsFinite(requested)?requested:196,Math.Min(140,max),max);
    }
    internal static string Label(string scope,string note,string code,bool compact){
        if(string.IsNullOrEmpty(scope))return "公开";
        if(!string.IsNullOrWhiteSpace(note))return "小组 · "+note.Trim();
        if(string.IsNullOrWhiteSpace(code))return "小组";
        return "小组 · "+(compact&&code.Length>4?code[..4]+"…":code);
    }
}
