using System;
using XivCircle;

const string id="BV14dxQemEZA";
const string query="?spm_id_from=333.788.player.switch&vd_source=test&p=3&t=42#part";
const string page="https://www.bilibili.com/video/"+id;
void Check(string raw,string expected){
    var result=BiliLink.Complete(raw);
    if(result!=expected||BiliLink.Complete(result)!=result)throw new Exception("Bili link completion failed");
}
Check(" bilibili.com/video/"+id+query+"\r\n",page+query);
Check("www.bilibili.com/video/"+id,page);
Check("//bilibili.com/video/"+id,page);
Check(id,page);
Check(id+query,page+query);
Check("av12345","https://www.bilibili.com/video/av12345");
foreach(var input in new[]{"b23.tv/AbCd","live.bilibili.com/14047?hotRank=0","m.bilibili.com/video/"+id})
    Check(input,"https://"+input);
foreach(var raw in new[]{page+query,"https://example.org/video?a=b","https://bilibili.com/video/"+id,
    "bilibili.com.example.org/video/"+id,"bilibili.com@example.org/video/"+id,"BV14dx","BV14dxQemEZAX","example.com/a",""})
    Check(raw,raw);
Console.WriteLine("PASS Bili links, IDs, query preservation, live rooms, short links, lookalike domains and repeat calls");
