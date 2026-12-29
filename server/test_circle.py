import http.client, json, threading, importlib.util
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
spec=importlib.util.spec_from_file_location("circle",Path(__file__).with_name("circle.py"))
c=importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)
srv=c.ThreadingHTTPServer(("127.0.0.1",0),c.Handler)
threading.Thread(target=srv.serve_forever,daemon=True).start()
def req(path,data=None,expected=200,method=None):
    h=http.client.HTTPConnection(*srv.server_address,timeout=3)
    body=None if data is None else iter([json.dumps(data).encode()])
    h.request(method or ("POST" if body else "GET"),"/api/rooms/"+path,body,encode_chunked=True)
    r=h.getresponse()
    if expected is None: return r.status
    assert r.status==expected,(path,r.status,expected)
    return json.loads(r.read())
loc="zone_1_1_5_grid_0_1"
tv=loc+"/tvs"
media=loc+"/media"
assert req("time")>0
a=req(tv,{"ownerId":"a","positionX":1,"isLocked":True})
assert not a["isLocked"]
b=req(tv,dict(a,ownerId="b",positionX=3))
assert req("batch/tvs",[loc])==[b]
assert req("house_1/tvs")==[]

def post(owner,item,code=200,**kw):
    return req(media,dict(ownerId=owner,currentUrl="https://example.org/"+item if item else "",**kw),code)
def check(current,*items):
    row=req(media)
    assert row["currentUrl"]==("https://example.org/"+current if current else ""),row
    assert json.loads(row["playlistJson"])==["https://example.org/"+i for i in items],row
post("a","a",durationMs=90000)
post("b","b",202)
post("c","c",202)
post("b","b",202)
post("a","a",isBackgroundSync=True,timecodeMs=5000,durationMs=90000)
post("b","b",409,isBackgroundSync=True)
post("a","a",playlistJson='["https://example.org/d"]')
post("c","a",playlistJson='["https://example.org/e"]')
check("a","b","c","d","e")
post("b","a",timecodeMs=5000,isPlaying=False,durationMs=90000)
with c.LOCK: c.ROOMS[loc]["stamp"]-=91
check("a","b","c","d","e")
post("b","a",timecodeMs=89000,isPlaying=True,durationMs=90000)
with c.LOCK: c.ROOMS[loc]["stamp"]-=2
assert req("batch/media",[loc])[0]["currentUrl"].endswith("/b")
check("b","c","d","e")
post("b","",409)
post("b","a",409)
post("b","b",durationMs=93042)
with c.LOCK: c.ROOMS[loc]["started"]-=6
post("b","")
check("c","d","e")
for item,rest in [("d",["e"]),("e",[]),("",[])]:
    with c.LOCK: c.ROOMS[loc]["started"]-=6
    post("viewer","")
    check(item,*rest)
req("house_1/tvs",{"ownerId":"c"})
req("house_1/media",{"ownerId":"c","currentUrl":"https://example.org/c"})
check("")
req(tv+"/"+a["id"]+"?ownerId=c",method="DELETE")
assert req(tv)==[] and req(media) is None
req(tv,{"ownerId":"a"})
gate=threading.Barrier(6)
def submit(i):
    gate.wait()
    return req(media,{"ownerId":str(i),"currentUrl":"https://example.org/"+str(i)},None)
with ThreadPoolExecutor(max_workers=6) as pool:
    results=list(pool.map(submit,range(6)))
assert sorted(results)==[200]+[202]*5,results
row=req(media)
assert len(set([row["currentUrl"]]+json.loads(row["playlistJson"])))==6
assert req(media)["currentUrl"].endswith("/"+str(results.index(200)))
print("Concurrent submissions:",results)
srv.shutdown()
srv.server_close()
print("PASS: anonymous create, edit, unlock, playback, batch, delete")
