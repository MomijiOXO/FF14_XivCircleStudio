import importlib.util
from pathlib import Path
spec=importlib.util.spec_from_file_location("c",Path(__file__).with_name("circle.py"))
c=importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)
def call(t,n=1,seq=0,ready=False,cmd="",item="",event=None):
    return c.session("zone_test",dict(peer=str(n)*32,seq=seq,ready=ready,cmd=cmd,pos=2000,length=9000,
        event=event or str(t)+cmd,url="https://example.org/"+item),t)[1]
call(0,2)
call(1,cmd="add",item="A")
call(2,cmd="add",item="B")
assert call(3,1,1,True)["phase"]=="loading"
assert call(4,2,1,True)["delay"]==3000
assert call(8,3,1,False)["pos"]==1000
assert call(9,1,1,True,"pause")["pos"]==2000
assert call(14,1,1,True,"resume")["delay"]==1000
assert call(22,1,1,True)["url"].endswith("/B")
assert call(23,1,1,True,"next")["seq"]==2
call(24,2)
assert call(25,1,2,True)["phase"]=="loading"
assert call(33,1,2,True)["delay"]==3000
call(34,1,2,True,"retry")
for i in range(35,65):
    call(i,2)
    r=call(i,1,3,True)
assert r["delay"]==3000
assert call(65,1,3,True,"next",event="unique")["phase"]=="idle"
assert call(66,1,4,True,"next",event="unique")["seq"]==4
print("PASS readiness barrier, late join, pause, resume, queue, stale command, disconnect, timeout, idempotence")
