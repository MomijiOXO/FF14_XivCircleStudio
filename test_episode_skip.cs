using System;
using XivCircle;
void Check(bool ok){if(!ok)throw new Exception("manual episode change regression");}
Check(EpisodeSkip.ShouldLookup(true,0,"",true));
Check(!EpisodeSkip.ShouldLookup(false,0,"",true));
Check(!EpisodeSkip.ShouldLookup(true,1,"",true));
Check(!EpisodeSkip.ShouldLookup(true,0,"candidate",true));
Check(!EpisodeSkip.ShouldLookup(true,0,"",false));
var request=new EpisodeSkip(12,7,10000);
Check(request.Current(12,true,1000)&&request.CanSuggest(7,0));
Check(!request.Current(13,true,1000)&&!request.Current(12,false,1000)&&!request.Current(12,true,10001));
Check(!request.CanSuggest(8,0)&&!request.CanSuggest(7,1));
var added=request with {Added="next"};
Check(added.CanPlay(8,["next"],""));
Check(!added.CanPlay(8,["next"],"duplicate"));
Check(!added.CanPlay(8,["other"],"")&&!added.CanPlay(9,["next"],""));
Check(!added.CanPlay(9,["manual","next"],""));
Console.WriteLine("PASS manual next eligibility, queue priority, duplicates, stale generation, cancellation");
