using System.Collections.Generic;
using System.Linq;
using XivMediaPlayer.Networking.Models;

namespace XivCircle;

internal static class ScreenTransfer {
    // The existing server changes the screen ID but does not return it.
    internal static TvPlacement Find(TvPlacement source, IEnumerable<TvPlacement> before, IEnumerable<TvPlacement> after){
        if(after==null)return null;
        var known=before.Where(t=>t!=null).Select(t=>t.Id).ToHashSet();
        var added=after.Where(t=>t!=null && t.LocationKey==source.LocationKey && !string.IsNullOrEmpty(t.Id)
            && !known.Contains(t.Id)).ToArray();
        if(added.Length==1)return added[0];
        var matches=added.Where(t=>t.PositionX==source.PositionX && t.PositionY==source.PositionY
            && t.PositionZ==source.PositionZ && t.ScaleX==source.ScaleX && t.ScaleY==source.ScaleY
            && t.RotationX==source.RotationX && t.RotationY==source.RotationY && t.RotationZ==source.RotationZ).ToArray();
        return matches.Length==1?matches[0]:null;
    }
}
