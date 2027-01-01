"""Run with websockets 15 installed. No game, public network or live database used."""
from http.client import HTTPConnection
import json
from pathlib import Path
import sys
import threading
sys.path.insert(0,str(Path(__file__).resolve().parent))
import circle as c
from circle_socket import Hub
from groups import Groups
from websockets.sync.client import connect

c.GROUPS=Groups(":memory:")
c.PUSH=Hub(c.dispatch,c.LOCK,0)
srv=c.ThreadingHTTPServer(("127.0.0.1",0),c.Handler)
threading.Thread(target=srv.serve_forever,daemon=True).start()
base="ws://127.0.0.1:%s/api/rooms/ws/"%c.PUSH.port
def http(path, data, key=""):
    conn=HTTPConnection(*srv.server_address,timeout=3)
    conn.request("POST","/api/rooms/"+path,json.dumps(data),{"X-Circle-Key":key})
    res=conn.getresponse()
    result=json.loads(res.read())
    conn.close()
    assert res.status==200,(res.status,result)
    return result

def rpc(ws, data, code=200):
    ws.send(json.dumps(data))
    while True:
        raw=ws.recv(timeout=2)
        if raw!="changed":break
    status,state=json.loads(raw)
    assert status==code,(status,code)
    return state

a,b="a"*32,"b"*32
p="zone_xcs1_hybrid/circle"
add=dict(peer=b,cmd="add",url="https://example.org/video",event="e")
with connect(base+p,proxy=None) as ws:
    assert rpc(ws,dict(peer=a))["canSocket"]
    assert http(p,add)["members"]==2
    assert ws.recv(timeout=2)=="changed"
    assert rpc(ws,dict(peer=a,seq=1,cmd="early",event="zero"))["phase"]=="loading"
    r=rpc(ws,dict(peer=a,seq=1,ready=True))
    assert (r["members"],r["ready"],r["phase"])==(2,1,"loading")
    assert rpc(ws,dict(peer=a,seq=0,cmd="early",event="old"))["phase"]=="loading"
    r=rpc(ws,dict(peer=a,seq=1,ready=True,cmd="early",event="now"))
    assert r["phase"]=="playing" and r["delay"]==1000
    assert http(p,dict(peer=b,seq=1,ready=True))["seq"]==1
    cmd=dict(peer=a,seq=1,ready=True,cmd="retry",event="same")
    assert rpc(ws,cmd)["seq"]==http(p,cmd)["seq"]==2
    assert http(p,dict(peer=b,watching=False))["members"]==1
    assert http(p,dict(peer=b,failed=True))["members"]==1
    assert rpc(ws,dict(peer=a,seq=2,ready=True))["phase"]=="playing"
    assert http(p,dict(peer=b,seq=2,ready=True))["phase"]=="playing"
print("PASS HTTP to WS notification, early start, duplicate fallback, failure, spectator and late join")

owner,guest="a"*64,"b"*64
club=http("groups",dict(action="create",name="test",nickname="owner"),owner)["groups"][0]
user=http("groups",dict(action="join",code=club["code"],nickname="user"),guest)["uid"]
path="groups/"+club["id"]+"/"+p
with connect(base+path,additional_headers={"X-Circle-Key":guest},proxy=None) as ws:
    assert rpc(ws,{})["members"]==1
    assert http(path,add,owner)["members"]==2
    assert ws.recv(timeout=2)=="changed"
    rpc(ws,dict(cmd="early",seq=1,event="denied"),403)
with connect(base+path,additional_headers={"X-Circle-Key":guest},proxy=None) as ws:
    rpc(ws,{})
    http("groups",dict(action="remove",id=club["id"],member=user),owner)
    assert ws.recv(timeout=2)=="changed"
    rpc(ws,{},403)
    assert http(path,dict(seq=1,ready=True),owner)["phase"]=="playing"
print("PASS server playback permission, removal from readiness and live authorization")
srv.shutdown()
