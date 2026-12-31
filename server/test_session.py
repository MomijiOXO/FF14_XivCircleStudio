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
for t,item in enumerate("ABCD",67):
    call(t,cmd="add",item=item)
call(71,1,5,True)
call(72,2,5,True)
r=call(76,1,5,True,"playNow","C",event="switch")
assert r["canPlayNow"] and r["seq"]==6 and r["url"].endswith("/C")
assert r["queue"]==["https://example.org/B","https://example.org/D"]
assert r["phase"]=="loading" and r["pos"]==r["length"]==r["ready"]==0
assert call(77,2,5,True,"playNow","B")["seq"]==6
assert call(78,1,6,True,"playNow","D",event="switch")["seq"]==6
assert call(79,1,6,True,"playNow","A")["phase"]=="loading"
assert call(80,2,6,True)["delay"]==3000
assert call(81,1,6,True,"next")["url"].endswith("/B")
print("PASS immediate switch, discard, queue order, stale picks, replay and readiness")
call(82,1,7,True)
call(83,2,7,True)
call(87,1,7,True,"pause")
assert call(88,1,7,True,"seek")["pos"]==2000
other=call(89,2,7,True)
assert other["phase"]=="paused" and other["pos"]==2000
call(90,2,7,True,"resume")
assert call(92,1,7,True,"seek")["pos"]==2000
assert call(93,2,7,True)["pos"]==3000
print("PASS synced exact seek while paused and playing")
print("PASS readiness barrier, late join, pause, resume, queue, stale command, disconnect, timeout, idempotence")

# A viewer joins at 10:00 and spends 5 seconds loading. Keep the original clock and queue.
def late(t,peer,ready=False,cmd='',url=''):
    return c.session(('group_a','zone_late'),dict(peer=str(peer)*32,seq=1,ready=ready,
        length=1800000,cmd=cmd,url=url,event=str(t)+cmd),t)[1]
late(0,1,cmd='add',url='https://example.org/film')
assert late(1,1,True)['delay']==3000
late(2,1,True,'add','https://example.org/next')
for t in range(5,605,5):late(t,1,True)
assert late(604,2)['pos']==600000
assert late(608,1,True)['pos']==604000
r=late(609,2,True)
assert (r['phase'],r['pos'],r['seq'],r['delay'])==('playing',605000,1,0)
assert r['queue']==['https://example.org/next']
assert late(610,1,True,'pause')['pos']==606000
late(611,3)
r=late(615,3,True)
assert (r['phase'],r['pos'],r['seq'])==('paused',606000,1)
assert late(616,1,True)['pos']==606000
print('PASS group late join after 5s loading, uninterrupted clock, queue and paused position')
