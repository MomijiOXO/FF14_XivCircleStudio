using System.Globalization;

namespace XivMediaPlayer.Windows;

internal static class SeekTime {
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
