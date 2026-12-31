using System;
using System.Text.RegularExpressions;

namespace XivCircle;

internal static class BiliLink {
    // Only complete known prefixes. Keep case-sensitive IDs, signed queries and fragments unchanged.
    internal static string Complete(string input){
        var text=input?.Trim()??"";
        if(text.Length==0||text.Length>4096)return text;
        if(Regex.IsMatch(text,@"\A(?:BV[A-Za-z0-9]{10}|av[0-9]{1,20})(?=[/?#]|\z)"))
            return "https://www.bilibili.com/video/"+text;
        var address=text.StartsWith("//",StringComparison.Ordinal)?text[2..]:text;
        int slash=address.IndexOf('/');
        if(slash<=0)return text;
        var host=address[..slash].ToLowerInvariant();
        return host switch{
            "bilibili.com"=>"https://www.bilibili.com"+address[slash..],
            "www.bilibili.com" or "m.bilibili.com" or "live.bilibili.com" or "b23.tv"=>"https://"+address,
            _=>text
        };
    }
}
