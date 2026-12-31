using System;
using XivCircle;
using XivMediaPlayer.Networking.Models;

TvPlacement Tv(string id,float x=5,string zone="zone_a")=>new(){
    Id=id,LocationKey=zone,PositionX=x,PositionY=2,RotationY=45,ScaleX=6,ScaleY=3
};
var source=Tv("original");
var before=new[]{Tv("same-place"),Tv("nearby",1)};
var moved=Tv("new-id");
void Check(bool ok){if(!ok)throw new Exception("Screen transfer mismatch");}
Check(ScreenTransfer.Find(source,before,[..before,moved])==moved);
Check(ScreenTransfer.Find(source,before,[Tv("foreign",5,"zone_b"),moved,Tv("other",9),..before])==moved);
Check(ScreenTransfer.Find(source,before,[moved,Tv("ambiguous")])==null);
Check(ScreenTransfer.Find(source,before,before)==null);
Check(ScreenTransfer.Find(source,before,null)==null);
Console.WriteLine("PASS new ID selection, co-located screens, concurrent edits, ambiguous and missing snapshots");
