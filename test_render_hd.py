"""Render synthetic videos with the real worker and inspect the shared frame."""
import http.server, mmap, os, struct, subprocess, tempfile, threading, time, uuid
from pathlib import Path
root = Path(__file__).resolve().parent
launcher = Path(os.environ["APPDATA"])/"XIVLauncherCN"
ffmpeg = launcher/"installedPlugins/XivMediaPlayer/0.1.7.6/ffmpeg.exe"
lib = Path(os.environ.get("CIRCLE_TEST_VLC", launcher/"pluginConfigs/XivCircleStudio/Dependencies/libvlc/win-x64")).resolve()

class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self,*args): pass

with tempfile.TemporaryDirectory() as tmp:
    server = http.server.ThreadingHTTPServer(("127.0.0.1",0),lambda *a:Quiet(*a,directory=tmp))
    threading.Thread(target=server.serve_forever,daemon=True).start()
    for w,h in [(1920,1080),(1080,1920),(640,360)]:
        path = Path(tmp)/("%s.mp4"%w)
        subprocess.run([str(ffmpeg),"-v","error","-f","lavfi","-i",f"color=c=red:s={w}x{h}:r=12","-t","2","-c:v","libx264","-preset","ultrafast","-movflags","faststart",str(path)],check=True,timeout=20)
        for height in [540,720,1080]:
            name=uuid.uuid4().hex
            with mmap.mmap(-1,height*height*16//9*4+64,tagname=name) as buf:
                proc=subprocess.Popen(["dotnet",str(root/"bin/worker/CirclePlayer.dll"),name,str(lib),"1080","default",str(height)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,text=True,cwd=lib)
                try:
                    proc.stdin.write(f"http://127.0.0.1:{server.server_port}/{path.name}\n")
                    proc.stdin.flush()
                    for _ in range(200):
                        time.sleep(.04)
                        seq,x,y=struct.unpack_from("<iii",buf)
                        if seq and seq%2==0 or proc.poll()!=None:break
                    small=min(w,h,height)
                    expected=(small*16//9,small) if w>h else (small,small*16//9)
                    assert seq and (x,y)==expected and buf[66]>150,(w,h,height,x,y)
                    print("PASS",w,h,height,x,y)
                finally:
                    proc.terminate()
                    proc.wait(timeout=8)
    server.shutdown()
