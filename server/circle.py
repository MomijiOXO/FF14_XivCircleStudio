"""XivCircle: open subset of the XivMediaPlayer room protocol."""
import sqlite3
import argparse, json, re, threading, time, uuid
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import unquote, urlsplit

ROOMS = {}
PUSH = None
LOCK = threading.Lock()
LIMIT = 262144
MAX_QUEUE = 100

def now():
    return datetime.now(timezone.utc).isoformat().replace("+00:00","Z")


def valid_url(url):
    return (isinstance(url,str) and 0<len(url)<=4096 and
            urlsplit(url).scheme in ("http","https") and bool(urlsplit(url).hostname))

def playlist(r):
    return json.dumps(r.get("queue",[]),separators=(",",":"))

def advance(r,t):
    old=r["media"]
    if old.get("currentUrl"):
        r.setdefault("retired",{})[old["currentUrl"]]=t
    nxt=r["queue"].pop(0) if r["queue"] else ""
    r.update(media=dict(locationKey=old["locationKey"],ownerId="",currentUrl=nxt,
                        timecodeMs=0,isPlaying=bool(nxt),durationMs=r.get("lengths",{}).pop(nxt,None),
                        isBackgroundSync=False,timestampUtc=now()),sender=None,
             stamp=t,started=t,updated=t,automatic=True)

def progress(r,t):
    m=r.get("media",{})
    length=m.get("durationMs")
    if m.get("currentUrl") and m.get("isPlaying") and length and length>0:
        if m.get("timecodeMs",0)+(t-r["stamp"])*1000 >= length:
            advance(r,t)

def snapshot(r,t):
    return dict(r["media"],playlistJson=playlist(r),
                dataAgeMs=int(1000*(t-r["stamp"])),idleTimeMs=0)

def submit(r,obj,t):
    url=obj.get("currentUrl") or ""
    sender=obj.get("ownerId")
    if sender is not None and not isinstance(sender,str): return 400,None
    bg=obj.get("isBackgroundSync",False)
    incoming=json.loads(obj.pop("playlistJson",None) or "[]")
    if url and not valid_url(url): return 400,None
    if not isinstance(incoming,list) or len(incoming)>MAX_QUEUE or not all(map(valid_url,incoming)):
        return 400,None
    if any(type(obj.get(k) or 0) is not int or not 0<=(obj.get(k) or 0)<2**53
           for k in ("timecodeMs","durationMs")): return 400,None
    obj["timecodeMs"]=obj.get("timecodeMs") or 0
    obj.setdefault("isPlaying",bool(url))
    progress(r,t)
    old=r.get("media",{}).get("currentUrl") or ""
    queue=r.setdefault("queue",[])
    retired=r["retired"]={u:v for u,v in r.get("retired",{}).items() if t-v<30}
    if bg and (url!=old or sender!=r.get("sender")): return 409,None
    if not url:
        if old:
            # Multiple viewers can signal the same end of stream.
            if bg or (r.get("automatic") and t-r["started"]<5): return 409,None
            if r.get("sender") is not None and sender!=r["sender"] and t-r["stamp"]<12: return 409,None
            advance(r,t)
        elif "media" not in r:
            r.update(media=dict(obj,currentUrl="",isPlaying=False,timestampUtc=now()),stamp=t)
        return 200,snapshot(r,t)
    if url!=old and url in retired and t-retired[url]<5: return 409,None
    if url!=old and old:
        # With no duration the plugin may call PlayNext instead of sending stop.
        if (queue and url==queue[0] and not r["media"].get("durationMs")
                and r["media"].get("isPlaying") and t-r["started"]>=5
                and (sender==r.get("sender") or r.get("sender") is None)
                and incoming==queue[1:] and (r.get("automatic") or sender==r.get("nativeSender","-"))):
            advance(r,t)
            r.update(media=dict(obj,timestampUtc=now()),stamp=t,sender=sender)
            return 200,snapshot(r,t)
        # First arriving new URL wins the next free slot. Never apply its
        # timecode or owner to the video that is currently on screen.
        if url not in queue:
            if len(queue)>=MAX_QUEUE: return 400,None
            queue.append(url)
        if obj.get("durationMs"):
            r.setdefault("lengths",{})[url]=obj["durationMs"]
        return 202,snapshot(r,t)
    if not bg:
        # A native queue paste sends a full local snapshot, possibly stale.
        additions=[]
        for u in incoming:
            if u!=url and u not in queue and u not in retired and u not in additions:
                additions.append(u)
        if len(queue)+len(additions)>MAX_QUEUE: return 400,None
        queue.extend(additions)
        if incoming and isinstance(sender,str):
            r["nativeSender"]=sender
        if additions and old: return 200,snapshot(r,t)
    if not old:
        r.update(started=t,automatic=False)
    obj.update(timestampUtc=now(),dataAgeMs=0)
    r.update(media=obj,stamp=t,sender=sender)
    return 200,snapshot(r,t)

# XivCircle V2. All session changes run under the same lock as placement writes.
SESSIONS={}
def session(key,msg,t):
    if not isinstance(msg,dict): return 400,None
    peer=msg.get("peer")
    if not isinstance(peer,str) or not re.fullmatch("[a-f0-9]{32}",peer): return 400,None
    for k in list(SESSIONS):
        if t-SESSIONS[k]["seen"]>600: del SESSIONS[k]
    if len(SESSIONS)>=256 and key not in SESSIONS: return 429,None
    s=SESSIONS.setdefault(key,dict(seen=t,peers={},queue=[],phase="idle",seq=0,url="",pos=0,start=t,length=0,events={}))
    s.setdefault("auto",False)
    s.setdefault("candidate","")
    s.setdefault("blocked",False)
    s.setdefault("generation",0)
    p=s["peers"]
    for k in list(p):
        if t-p[k][0]>p[k][2]: del p[k]
    watching=msg.get("watching",True) is not False and msg.get("failed") is not True
    if watching and len(p)>=48 and peer not in p: return 429,None
    s["seen"]=t
    def select(url):
        s.update(candidate="",blocked=bool(s["queue"]),generation=s["generation"]+1)
        s.update(seq=s["seq"]+1,url=url,phase="loading" if url else "idle",pos=0,start=t,length=0)
    def next_item():
        select(s["queue"].pop(0) if s["queue"] else s["candidate"])
    def position():
        return s["pos"]+(max(0,int((t-s["start"])*1000)) if s["phase"]=="playing" else 0)
    same=msg.get("seq")==s["seq"]
    ready=same and msg.get("ready") is True
    if watching:
        p[peer]=(t,s["seq"] if ready else -1,23 if msg.get("_socket") else 8)
    else:
        p.pop(peer,None)
    if ready and not s["length"]:
        length=msg.get("length")
        if type(length)==int and 0<length<604800000: s["length"]=length
    cmd=msg.get("cmd")
    event=msg.get("event")
    note=""
    fresh=isinstance(event,str) and len(event)<=64 and event not in s["events"]
    if cmd and fresh:
        s["events"][event]=t
        if len(s["events"])>512: del s["events"][next(iter(s["events"]))]
        if cmd=="add":
            url=msg.get("url")
            if not valid_url(url) or urlsplit(url).username is not None: return 400,None
            if not s["url"]: select(url)
            elif url==s["url"] or url in s["queue"]: note="已在列表中"
            elif len(s["queue"])>=100: note="列表已满"
            else:
                s["queue"].append(url)
                s.update(candidate="",blocked=True,generation=s["generation"]+1)
        elif same and cmd in ("autoOn","autoOff"):
            s.update(auto=cmd=="autoOn",candidate="",blocked=bool(s["queue"]),generation=s["generation"]+1)
        elif same and cmd=="autoNext":
            url=msg.get("url")
            if (s["auto"] and not s["blocked"] and not s["queue"] and not s["candidate"]
                and s["phase"]=="playing" and s["length"] and position()*5>=4*s["length"]
                and msg.get("pos")==s["generation"] and isinstance(url,str) and len(url)<128
                and re.fullmatch(r"https://www\.bilibili\.com/video/BV[a-zA-Z0-9]{10}/(?:\?p=[1-9][0-9]{0,4})?",url)
                and re.match(r"https?://(?:(?:www|m)\.)?bilibili\.com/video/(?:BV[a-zA-Z0-9]{10}|av[0-9]+)(?:[/?#]|$)",s["url"],re.I)
                and url!=s["url"]):
                s["candidate"]=url
        elif cmd=="clear": s["queue"].clear()
        elif cmd=="leave": p.pop(peer,None)
        elif cmd=="playNow":
            url=msg.get("url")
            if not same or url not in s["queue"]:
                note="播放内容或待播列表已变化，请重新选择"
            else:
                s["queue"].remove(url)
                select(url)
                note="已切换，等待成员就绪"
        elif same:
            if cmd=="next": next_item()
            elif cmd=="stop": s["queue"].clear(); select("")
            elif cmd=="pause" and s["phase"]=="playing": s.update(pos=position(),phase="paused")
            elif cmd=="resume" and s["phase"]=="paused": s.update(start=t+1,phase="playing")
            elif cmd=="seek" and s["phase"] in ("paused","playing") and s["length"] and type(msg.get("pos"))==int:
                s.update(pos=max(0,min(msg["pos"],s["length"]-1)),start=t)
            elif cmd=="ended" and s["phase"]=="playing" and ready and position()>1000 and (not s["length"] or position()+2000>=s["length"]): next_item()
            elif cmd=="remove" and msg.get("url") in s["queue"]: s["queue"].remove(msg["url"])
            elif cmd=="retry" and s["url"]:
                blocked=s["blocked"]
                select(s["url"])
                s["blocked"]=blocked
    if s["phase"]=="playing" and s["length"] and position()>=s["length"]: next_item()
    count=sum(x[1]==s["seq"] for x in p.values())
    early=s["phase"]=="loading" and same and cmd=="early" and bool(event) and fresh
    if early and not count: note="还没有成员准备好"
    if s["phase"]=="loading" and count and (early or count==len(p) or t-s["start"]>=30):
        s.update(start=t+(1 if len(p)>1 else 0),phase="playing")
    if s["phase"]=="loading" and watching and peer in p:
        p[peer]=(*p[peer][:2],8)
    if PUSH:
        signature=(s["seq"],s["phase"],s["start"],s["pos"],s["length"],s["generation"],
                   tuple(s["queue"]),s["candidate"],len(p),count)
        if signature!=s.get("signature"):
            s["signature"]=signature
            PUSH.changed(key)
    return 200,dict(canEarly=True,canAudience=True,canSocket=PUSH is not None,seq=s["seq"],phase=s["phase"],url=s["url"],queue=s["queue"][:],members=len(p),ready=count,
        delay=max(0,round((s["start"]-t)*1000)) if s["phase"]=="playing" else 0,
        wait=max(0,round(30-(t-s["start"]))) if s["phase"]=="loading" else 0,
        pos=position(),length=s["length"],note=note,canPlayNow=True,
        canAuto=True,auto=s["auto"],autoNext=s["candidate"],autoBlocked=s["blocked"],autoGeneration=s["generation"],screens=list(ROOMS.get(key,{}).get("tvs",{}).values()))


GROUPS=None
def dispatch(method,path,data,token="",socket=False):
    route=unquote(urlsplit(path).path).split("/")[3:]
    if route and route[-1]=="circle" and isinstance(data,dict):
        data=dict(data,_socket=socket)
    code,result=_dispatch(method,path,data,token)
    if PUSH and code<300 and method in ("POST","DELETE"):
        if route==["groups"] and isinstance(data,dict):
            action=data.get("action")
            if action=="transfer":
                for g in (data.get("id",""),data.get("target","")):
                    loc=data["location"]
                    PUSH.changed((g,loc) if g else loc)
            elif action in ("grant","kick","remove","leave","disband"):
                PUSH.group(data.get("id"))
        elif len(route)>=3 and route[0]=="groups" and route[2]!="batch" and route[3:4]==["tvs"]:
            PUSH.changed((route[1],route[2]))
        elif len(route)>=2 and route[1]=="tvs" and route[0]!="batch":
            PUSH.changed(route[0])
    return code,result

def _dispatch(method,path,data,token=""):
    global GROUPS
    parts = unquote(urlsplit(path).path).split("/")
    if parts[:3]!=["","api","rooms"]: return 404,None
    route = parts[3:]
    if route[:1]==["groups"]:
        from groups import Groups
        if GROUPS is None: GROUPS=Groups("groups.sqlite3")
        return GROUPS.handle(method,route[1:],data,token,ROOMS,SESSIONS,session,now)
    if route==["time"] and method=="GET": return 200,int(time.time()*1000)
    if len(route) not in (2,3): return 404,None
    key,kind = route[:2]
    if kind=="circle" and len(route)==2 and method=="POST" and 0<len(key)<=256 and key.startswith(("house_","zone_","island_")):
        return session(key,data,time.monotonic())
    if kind not in ("tvs","media"): return 404,None
    t=time.monotonic()
    for k in list(ROOMS):
        if t-ROOMS[k]["updated"]>86400: del ROOMS[k]
    def read(loc):
        r=ROOMS.get(loc,{})
        if kind=="tvs": return list(r.get("tvs",{}).values())
        if "media" not in r: return None
        progress(r,t)
        return snapshot(r,t)
    def valid(x):
        return isinstance(x,str) and 0<len(x)<=256 and x.startswith(("house_","zone_","island_"))
    if key=="batch" and len(route)==2 and method=="POST" and kind in ("tvs","media"):
        if not isinstance(data,list) or len(data)>128 or not all(map(valid,data)): return 400,None
        rows=[read(x) for x in dict.fromkeys(data)]
        return 200,([item for row in rows for item in row] if kind=="tvs" else list(filter(None,rows)))
    if not valid(key): return 404,None
    if method=="GET" and len(route)==2: return 200,read(key)
    if kind not in ("tvs","media"): return 404,None
    idx=key
    if method=="DELETE" and kind=="tvs" and len(route)==3:
        r=ROOMS.get(idx)
        if not r or not r["tvs"].pop(route[2],None): return 404,None
        if not r["tvs"]: del ROOMS[idx]
        return 200,True
    if method!="POST" or len(route)!=2 or not isinstance(data,dict): return 400,None
    if idx not in ROOMS and len(ROOMS)>=256: return 429,None
    r=ROOMS.get(idx,{"tvs":{}})
    obj={k[:1].lower()+k[1:]:v for k,v in data.items()}
    obj.update(locationKey=key)
    if kind=="tvs":
        ident=obj.get("id") or str(uuid.uuid4())
        if not isinstance(ident,str) or not re.fullmatch(r"[A-Za-z0-9_-]{1,100}",ident): return 400,None
        if ident not in r["tvs"] and len(r["tvs"])>=8: return 409,None
        if len(json.dumps(obj))>32768: return 413,None
        obj.update(id=ident,lastUpdated=now(),isLocked=False,discordOwnerId=None,allowedDiscordOwnerIdsJson=None)
        r["tvs"][ident]=obj
    else:
        if not r["tvs"]: return 409,None
        code,result=submit(r,obj,t)
        if code<300: r["updated"]=t
        return code,result
    r["updated"]=t
    ROOMS[idx]=r
    return 200,obj

class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def setup(self):
        super().setup()
        self.connection.settimeout(10)
    def payload(self,size):
        if not self.headers.get("Transfer-Encoding"):
            return self.rfile.read(size)
        if self.headers["Transfer-Encoding"].lower()!="chunked" or "Content-Length" in self.headers:
            raise ValueError()
        buf=bytearray()
        for _ in range(2048):
            line=self.rfile.readline(128)
            if not line.endswith(b"\r\n"): raise ValueError()
            n=int(line.split(b";")[0],16)
            if n<0 or len(buf)+n>LIMIT: raise ValueError()
            buf.extend(self.rfile.read(n))
            if self.rfile.read(2)!=b"\r\n": raise ValueError()
            if not n: return buf
        raise ValueError()
    def run_request(self):
        try:
            size=int(self.headers.get("Content-Length","0"))
            if size<0 or size>LIMIT:
                code,body=413,None
            else:
                payload=self.payload(size)
                data=json.loads(payload) if payload else None
                with LOCK: code,body=dispatch(self.command,self.path,data,self.headers.get("X-Circle-Key",""))
            raw=json.dumps(body,allow_nan=False).encode()
        except (TypeError,ValueError,RecursionError,OverflowError):
            code,raw=400,b"null"
        except (OSError,sqlite3.Error):
            code,raw=503,b"null"
        self.send_response(code)
        self.send_header("Content-Type","application/json")
        self.send_header("Cache-Control","no-store")
        self.send_header("Content-Length",str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)
    do_GET=do_POST=do_DELETE=run_request

if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("action",choices=["serve"])
    p.add_argument("--port",type=int,default=17826)
    p.add_argument("--ws-port",type=int,default=17827)
    args=p.parse_args()
    if args.ws_port:
        try:
            from circle_socket import Hub
            PUSH=Hub(dispatch,LOCK,args.ws_port)
        except (ImportError,OSError) as exc:
            print("HTTP only:",exc,flush=True)
    ThreadingHTTPServer(("127.0.0.1",args.port),Handler).serve_forever()
