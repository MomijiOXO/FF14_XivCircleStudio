from pathlib import Path
import sys, tempfile, zipfile, subprocess, os, json, shutil, sqlite3, time, urllib.request, hashlib

old={"circle.py":"e19009aa49a510e43a1ac95e194d0f2e43ab71ed0749a580807323a3e2254129",
     "groups.py":"4c5190c414ce958029f29512bad049e904a1a79e77578842f7068215213f0f06"}
files=["websockets","websockets-15.0.1.dist-info","circle_socket.py","groups.py","circle.py"]
app=Path("/opt/xivcircle")
db=Path("/var/lib/xivcircle/groups.sqlite3")

def check(ok,why):
    if not ok: raise RuntimeError(why)

def unit(action):
    subprocess.run(["systemctl",action,"xivcircle"],check=True,timeout=60)

def probe(base):
    from websockets.sync.client import connect
    import secrets
    peer=secrets.token_hex(16)
    path="zone_xcs1_probe_"+peer+"/circle"
    data=dict(peer=peer,watching=False)
    base=base.rstrip("/")
    local=base=="http://127.0.0.1:17826"
    check(local or base.startswith("https://"),"Use HTTPS site URL")
    req=urllib.request.Request(base+"/api/rooms/"+path,json.dumps(data).encode(),{"Content-Type":"application/json"})
    with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(req,timeout=5) as r:
        s=json.load(r)
        check(s.get("canEarly") and s.get("canSocket") and s.get("canAudience"),"HTTP capabilities missing")
    wsbase="ws://127.0.0.1:17827" if local else "wss://"+base[8:]
    with connect(wsbase+"/api/rooms/ws/"+path,proxy=None,open_timeout=5,close_timeout=2) as ws:
        ws.send(json.dumps(data))
        code,state=json.loads(ws.recv(timeout=5))
        check(code==200 and state["canEarly"] and state["members"]==0,"Socket probe failed")
    print("PASS HTTP + WebSocket",base)

def upgrade(stage):
    check(os.getuid()==0 and db.is_file() and not db.is_symlink(),"Use sudo and check database")
    check(app.resolve()==app and app.stat().st_uid==0 and not app.stat().st_mode&0o022,"Unexpected install directory")
    for name,sha in old.items():
        p=app/name
        check(not p.is_symlink() and hashlib.sha256(p.read_bytes()).hexdigest()==sha,"Expected Studio 0.4.6: "+name)
    for name in files[:3]:
        check(not (app/name).exists() and not (app/name).is_symlink(),"Existing file: "+name)
    unit("is-active")
    backup=Path("/root")/("xivcircle-hybrid-"+str(time.time_ns()))
    backup.mkdir(mode=0o700)
    for name in old: shutil.copy2(app/name,backup/name)
    print("Backup:",backup,flush=True)
    with tempfile.TemporaryDirectory(dir=app) as tmp:
        for name in files:
            src=stage/name
            dest=Path(tmp)/name
            if src.is_dir(): shutil.copytree(src,dest)
            else: shutil.copyfile(src,dest)
            for p in [dest,*dest.rglob("*")]:p.chmod(0o755 if p.is_dir() else 0o644)
        installed=[]
        unit("stop")
        try:
            src=sqlite3.connect(db.as_uri()+"?mode=ro",uri=True)
            dst=sqlite3.connect(str(backup/db.name))
            try:
                src.backup(dst)
                check(dst.execute("pragma integrity_check").fetchone()==("ok",),"Backup failed")
            finally:
                dst.close()
                src.close()
            for name in files:
                os.replace(Path(tmp)/name,app/name)
                installed.append(name)
            unit("start")
            time.sleep(2)
            unit("is-active")
            probe("http://127.0.0.1:17826")
        except BaseException:
            for name in reversed(installed):
                if name in old: shutil.copy2(backup/name,app/name)
                else: os.replace(app/name,Path(tmp)/name)
            unit("restart")
            print("Restored previous code")
            raise
    print("Studio hybrid OK")

def main():
    check(sys.version_info>=(3,9),"Python 3.9+ required")
    mode=sys.argv[1:]
    with tempfile.TemporaryDirectory() as tmp:
        stage=Path(tmp)
        with zipfile.ZipFile(sys.argv[0]) as z:z.extractall(stage)
        sys.path.insert(0,tmp)
        if len(mode)==2 and mode[0]=="verify":
            return probe(mode[1])
        check(mode in (["test"],["upgrade"]),"Use test, upgrade or verify URL")
        for test in ("test_circle","test_groups","test_session","test_isolation","test_hybrid"):
            subprocess.run([sys.executable,"-I","-B","-c","import sys,runpy;sys.path.insert(0,sys.argv[1]);runpy.run_path(sys.argv[2])",tmp,str(stage/(test+".py"))],cwd=tmp,check=True,timeout=60)
        if mode==["upgrade"]:upgrade(stage)
if __name__=="__main__":main()
