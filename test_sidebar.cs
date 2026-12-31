using System;
using XivCircle;

void Check(bool ok){if(!ok)throw new Exception("Sidebar regression");}
const string code="ABCDEF123456";
Check(ScreenSidebar.Label("","test",code,true)=="公开");
Check(ScreenSidebar.Label("group","",code,true)=="ABCD…");
Check(ScreenSidebar.Label("group",null,code,false)==code);
Check(ScreenSidebar.Label("group","朋友##1",code,true)=="朋友##1");
Check(ScreenSidebar.Label("group","朋友##1",code,false)=="朋友##1");
Check(ScreenSidebar.Label("group",null,null,true)=="未获取组码");
Check(ScreenSidebar.Entry("屏幕 1","公开",true)=="屏幕 1 · 公开（只读）");
Check(ScreenSidebar.Entry("屏幕 2","朋友",false)=="屏幕 2 · 朋友");
Check(ScreenSidebar.Entry("屏幕 3","ABCD…",true,true)=="屏幕 3 · ABCD…\n（只读）");
Check(ScreenSidebar.Width(196,580)==196);
Check(ScreenSidebar.Width(320,580)==312);
Check(ScreenSidebar.Width(-100,580)==140);
Check(ScreenSidebar.Width(float.NaN,580)==196);
for(int i=10;i<1000;i++){
    float w=ScreenSidebar.Width(800,i);
    Check(w>0 && w<i && i-w>=Math.Min(268,i*0.62f)-0.01f);
}
Console.WriteLine("PASS sidebar labels, note precedence, expanded code and pane limits");
