"""Two real video workers, loopback HTTP, independent polling and delayed readiness."""
from pathlib import Path
import importlib.util, os, subprocess as sp, threading, http.server, tempfile, uuid, time, mmap, json, urllib.request
root=Path(__file__).resolve().parent
p=Path(os.environ["APPDATA"])/"XIVLauncherCN"
old=max((d for d in (p/"installedPlugins/XivCircleStudio").iterdir() if (d/"ffmpeg.exe").exists()),key=lambda d:d.stat().st_mtime)
lib=Path(os.getenv("CIRCLE_TEST_VLC",str(p/"pluginConfigs/XivCircleStudio/Dependencies/libvlc/win-x64")))
spec=importlib.util.spec_from_file_location("circle",root/"server/circle.py")
c=importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)
srv=c.ThreadingHTTPServer(("127.0.0.1",0),c.Handler)
threading.Thread(target=srv.serve_forever,daemon=True).start()
class Handler(http.server.SimpleHTTPRequestHandler):
 def log_message(self,*a): pass
with tempfile.TemporaryDirectory() as d:
 sp.run([str(old/"ffmpeg.exe"),"-v","error","-f","lavfi","-i","testsrc2=size=320x180:rate=24","-t","15","-c:v","libx264","-movflags","faststart",d+"/test.mp4"],check=True,timeout=20)
 video=http.server.ThreadingHTTPServer(('127.0.0.1',0),lambda *a:Handler(*a,directory=d))
 threading.Thread(target=video.serve_forever,daemon=True).start()
 url="http://127.0.0.1:%d/test.mp4"%video.server_port
 api="http://127.0.0.1:%d/api/rooms/zone_xcs1_lab/circle"%srv.server_port
 class Client:
    def __init__(self):
        self.id=uuid.uuid4().hex
        self.map=mmap.mmap(-1,960*540*4+64,tagname=self.id)
        self.proc=sp.Popen(["dotnet",str(root/"bin/worker/CirclePlayer.dll"),self.id,str(lib),str(old/"yt-dlp.exe")],stdin=sp.PIPE,stdout=sp.PIPE,stderr=sp.DEVNULL,text=True,cwd=lib)
        self.seq=0;self.ready=False;self.started=False;self.pos=0;self.state=0
        threading.Thread(target=self.read,daemon=True).start()
    def read(self):
        for line in self.proc.stdout:
            parts=line.split()
            if len(parts)==4:
                self.pos=int(parts[1]);self.state=int(parts[3]);self.ready=parts[0]=="ready"
    def send(self,s):
        self.proc.stdin.write(s+"\n");self.proc.stdin.flush()
    def poll(self,cmd=""):
        data=dict(peer=self.id,cmd=cmd,url=url,event=uuid.uuid4().hex,seq=self.seq,ready=self.ready,length=15000)
        with urllib.request.urlopen(api,json.dumps(data).encode(),timeout=2) as response:r=json.load(response)
        self.seq=r["seq"]
        if r["phase"]=="playing" and not self.started:
            self.started=True; threading.Timer(r["delay"]/1000,self.send,["play"]).start()
        if r["phase"]=="paused":self.send("pause")
        return r
 a=Client();b=Client()
 try:
    a.poll();b.poll();a.poll("add");b.poll()
    a.send(url);a.send("v 0")
    start=time.monotonic()
    while not a.ready and time.monotonic()-start<30:
        b.poll();a.poll();time.sleep(.3)
    assert a.ready and a.poll()["phase"]=="loading"
    time.sleep(.6)
    assert a.state==4 and a.pos<250
    b.send(url);b.send("v 0")
    for _ in range(220):
        a.poll();b.poll()
        if a.started and b.started:break
        time.sleep(.12)
    assert a.started and b.started
    time.sleep(1)
    assert a.state==b.state==4
    time.sleep(4.5)
    print("Playback positions (ms)",a.pos,b.pos)
    assert min(a.pos,b.pos)>1000 and abs(a.pos-b.pos)<700
    samples=[x.map[64::256] for x in (a,b)]
    time.sleep(.5)
    for x,before in zip((a,b),samples):
        assert len(set(before))>10 and before!=x.map[64::256], "missing or frozen pixels"
    print("PASS both workers produced changing video pixels")
    a.poll("pause");b.poll();time.sleep(.6)
    assert a.state==b.state==4
    print("PASS first frame hold, shared countdown, video playback, group pause")
 finally:
    for client in (a,b):
        client.proc.kill();client.proc.wait();client.map.close()
    video.shutdown();srv.shutdown()

