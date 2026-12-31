using System.Globalization;

namespace XivMediaPlayer.Windows;

internal static class SeekTime {
    internal static string Progress(long positionMs,long durationMs)=>
        $"{Format(System.Math.Min(positionMs,durationMs))} / {Format(durationMs)}";

    internal static string Format(long milliseconds){
        long total=System.Math.Max(0,milliseconds)/1000;
        return string.Create(CultureInfo.InvariantCulture,$"{total/60:00}:{total%60:00}");
    }

    internal static bool TryParse(string minutes,string seconds,long lengthMs,out long targetMs){
        targetMs=0;
        if(!int.TryParse(minutes,NumberStyles.None,CultureInfo.InvariantCulture,out int m)||
           !int.TryParse(seconds,NumberStyles.None,CultureInfo.InvariantCulture,out int s)||s>=60)
            return false;
        long value=(m*60L+s)*1000L;
        if(value>=lengthMs)return false;
        targetMs=value;
        return true;
    }
}
