using System;
using System.Collections.Generic;
using System.Linq;
using XivCircle;
using XivMediaPlayer.Networking.Models;

const string loc="zone_a";
var pub=new TvPlacement{Id="same",LocationKey=loc,PositionX=1};
var a=new TvPlacement{Id="same",LocationKey=loc,PositionX=2};
var b=new TvPlacement{Id="third",LocationKey=loc};
var other=new TvPlacement{Id="elsewhere",LocationKey="zone_b"};
var directory=new ScreenDirectory();
bool Follow(string watch,string edit,string empty,bool screen=false,bool busy=false)=>
    ScreenDirectory.FollowWatchWhenEmpty(watch,false,edit,loc,empty,screen,busy);
var owner=Follow("","A",loc)?"":"A";
Check(ScreenDirectory.CanModify("",false,owner,0,4));
Check(Follow("A","",loc)&&Follow("B","A",loc));
Check(!ScreenDirectory.CanModify("B",false,"B",0,4));
Check(!Follow("","A",loc,screen:true)&&!Follow("","A",loc,busy:true));
Check(!Follow("","A",null)&&!Follow("","A","zone_b")&&!Follow("A","A",loc));
Console.WriteLine("PASS last screen deleted, public creation, group rights, pending load and retained selection");
foreach(int mask in new[]{4,8,16,32,64}){
    Check(!ScreenDirectory.CanModify("",false,"A",127,mask));
    Check(!ScreenDirectory.CanModify("B",false,"A",127,mask));
    Check(!ScreenDirectory.CanModify("A",false,"",127,mask));
    Check(ScreenDirectory.CanModify("",false,"",0,mask));
    Check(ScreenDirectory.CanModify("A",false,"A",mask,mask));
    Check(ScreenDirectory.CanModify("B",true,"A",mask,mask));
    Check(!ScreenDirectory.CanModify("B",true,"A",0,mask));
}
Console.WriteLine("PASS out-of-scope read-only and group permissions across public, group and all");
void Check(bool condition){if(!condition)throw new Exception("Screen directory regression");}
directory.Reset(loc);
directory.Replace("",[pub,other]);
directory.Replace("A",[a]);
directory.Replace("B",[b]);
var ids=ScreenDirectory.OtherScopes("A",["B","B","A","removed"],["A","B","empty"]);
Check(ids.ToHashSet().SetEquals(["","B"]));
var selected=directory.Take("A").Single();
Check(selected==a && directory.Owner(a)==null && directory.Owner(pub)=="");
var editor=new List<TvPlacement>{selected};
foreach(var watch in new[]{"","A","B",""}){
    var rows=editor.ToList();
    directory.Append(rows,loc,"A",["A","B"]);
    Check(rows.Count==3 && rows.Contains(pub) && rows.Contains(a) && rows.Contains(b));
    var expected=watch=="A"?a:watch=="B"?b:pub;
    var visible=ScreenDirectory.ForPlayback(watch,"A",editor,loc,loc,[expected,other]);
    Check(visible.Single()==expected && editor.Single()==a);
}
Check(ScreenDirectory.ForPlayback("","A",editor,loc,"zone_b",[pub]).Count==0);
Check(ScreenDirectory.ForPlayback("","A",editor,loc,loc,null).Count==0);
var remaining=editor.ToList();
directory.Append(remaining,loc,"A",["A"]);
Check(remaining.Count==2&&!remaining.Contains(b));
directory.Reset("zone_b");
Check(directory.Owner(pub)==null && directory.Owner(b)==null);
Console.WriteLine("PASS independent viewing and editing, same ID in two scopes, hidden group, membership loss, location change");
