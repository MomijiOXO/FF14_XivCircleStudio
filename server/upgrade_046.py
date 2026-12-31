# Offline upgrade from Studio 0.4.3 through 0.4.5.1. Run with sudo python3 -I.
from pathlib import Path
from hashlib import sha256
import sqlite3, subprocess, shutil, time, os, urllib.request, json, secrets

def check(ok, message):
    if not ok:
        raise RuntimeError(message)

def patch(name,data):
    version=sha256(data).hexdigest()
    lines=data.splitlines(True)
    if name=='circle.py':
        expected='e19009aa49a510e43a1ac95e194d0f2e43ab71ed0749a580807323a3e2254129'
        if version==expected:return data
        check(version=='f43c387e950fcec77318e990d517474316f889ccd0a069131fbf08f46fc1e871','Unsupported circle.py')
        lines[173:174]=[b'        pos=position(),length=s["length"],note=note,canPlayNow=True,\n', b'        canAuto=True,auto=s["auto"],autoNext=s["candidate"],autoBlocked=s["blocked"],autoGeneration=s["generation"],screens=list(ROOMS.get(key,{}).get("tvs",{}).values()))\n']
        lines[169:170]=[b'        s.update(start=t+(1 if len(p)>1 else 0),phase="playing")\n']
        lines[165:166]=[b'            elif cmd=="retry" and s["url"]:\n', b'                blocked=s["blocked"]\n', b'                select(s["url"])\n', b'                s["blocked"]=blocked\n']
        lines[145:146]=[b'            else:\n', b'                s["queue"].append(url)\n', b'                s.update(candidate="",blocked=True,generation=s["generation"]+1)\n', b'        elif same and cmd in ("autoOn","autoOff"):\n', b'            s.update(auto=cmd=="autoOn",candidate="",blocked=bool(s["queue"]),generation=s["generation"]+1)\n', b'        elif same and cmd=="autoNext":\n', b'            url=msg.get("url")\n', b'            if (s["auto"] and not s["blocked"] and not s["queue"] and not s["candidate"]\n', b'                and s["phase"]=="playing" and s["length"] and position()*5>=4*s["length"]\n', b'                and msg.get("pos")==s["generation"] and isinstance(url,str) and len(url)<128\n', b'                and re.fullmatch(r"https://www\\.bilibili\\.com/video/BV[a-zA-Z0-9]{10}/(?:\\?p=[1-9][0-9]{0,4})?",url)\n', b'                and re.match(r"https?://(?:(?:www|m)\\.)?bilibili\\.com/video/(?:BV[a-zA-Z0-9]{10}|av[0-9]+)(?:[/?#]|$)",s["url"],re.I)\n', b'                and url!=s["url"]):\n', b'                s["candidate"]=url\n']
        lines[124:125]=[b'        select(s["queue"].pop(0) if s["queue"] else s["candidate"])\n']
        lines[122:122]=[b'        s.update(candidate="",blocked=bool(s["queue"]),generation=s["generation"]+1)\n']
        lines[116:116]=[b'    s.setdefault("auto",False)\n', b'    s.setdefault("candidate","")\n', b'    s.setdefault("blocked",False)\n', b'    s.setdefault("generation",0)\n']
    if name=='groups.py':
        expected='4c5190c414ce958029f29512bad049e904a1a79e77578842f7068215213f0f06'
        if version==expected:return data
        check(version=='3d0d39b6acdd1ff64537d12f3a59393a1f4df12def4afd08d290fa3dd406acf9','Unsupported groups.py')
        lines[189:189]=[b"                if cmd in ('autoOn','autoNext') and not rights&ADD:return 403,None\n"]
        lines[19:20]=[b"ACTIONS = {'add':ADD, **dict.fromkeys(('pause','resume','next','playNow','stop','seek','remove','retry','clear','autoOn','autoOff','autoNext'),PLAY)}\n"]
    updated=b''.join(lines)
    check(sha256(updated).hexdigest()==expected,'Patch mismatch')
    compile(updated,name,'exec')
    return updated

def service(cmd):
    subprocess.run(['systemctl',cmd,'xivcircle'],check=True)

def probe():
    http=urllib.request.build_opener(urllib.request.ProxyHandler({}))
    owner,member=secrets.token_hex(32),secrets.token_hex(32)
    def post(token,action,**args):
        data=json.dumps(dict(action=action,nickname='test',**args)).encode()
        req=urllib.request.Request('http://127.0.0.1:17826/api/rooms/groups',data,
            {'Content-Type':'application/json','X-Circle-Key':token})
        with http.open(req,timeout=5) as resp:
            return json.load(resp)
    g=post(owner,'create',name='Upgrade check')['groups'][0]
    try:
        uid=post(member,'join',code=g['code'])['uid']
        post(owner,'grant',id=g['id'],member=uid,rights=1)
        peer=secrets.token_hex(16)
        def command(cmd,url,seq=1,ready=False):
            data=json.dumps(dict(peer=peer,cmd=cmd,url=url,seq=seq,ready=ready,event=secrets.token_hex(16))).encode()
            req=urllib.request.Request('http://127.0.0.1:17826/api/rooms/groups/'+g['id']+'/zone_xcs1_046probe/circle',data,
                {'Content-Type':'application/json','X-Circle-Key':owner})
            with http.open(req,timeout=5) as resp:return json.load(resp)
        command('add','https://example.org/a')
        command('add','https://example.org/b')
        result=command('playNow','https://example.org/b')
        check(result['url']=='https://example.org/b' and not result['queue'],'Immediate play failed')
        started=command('','',result['seq'],True)
        check(started.get('canAuto') and started['phase']=='playing' and started['delay']==0,'Single viewer start failed')
        post(owner,'remove',id=g['id'],member=uid)
        check(not post(member,'list')['groups'],'Removal failed')
        joined=post(member,'join',code=g['code'])
        check(joined['uid']==uid and joined['groups'][0]['rights']==0,'Rejoin failed')
    finally:
        post(owner,'disband',id=g['id'])

def main():
    db=Path('/var/lib/xivcircle/groups.sqlite3')
    check(os.getuid()==0 and db.is_file() and not db.is_symlink(),'Check service paths and sudo')
    changes={}
    for name in ('circle.py','groups.py'):
        path=Path('/opt/xivcircle')/name
        check(not path.is_symlink(),'Unexpected link')
        before=path.read_bytes()
        after=patch(name,before)
        if before!=after:changes[path]=after
    service('is-active')
    if not changes:
        probe()
        print('Studio 0.4.6 OK')
        return
    backup=Path('/root')/('xivcircle-046-'+str(time.time_ns()))
    backup.mkdir(mode=0o700)
    print('Backup:',backup,flush=True)
    pending={}
    for path,content in changes.items():
        shutil.copy2(path,backup/path.name)
        tmp=path.with_name(path.name+'.046-'+str(time.time_ns()))
        with tmp.open('xb') as out:out.write(content)
        tmp.chmod(0o644)
        pending[path]=tmp
    service('stop')
    try:
        src=sqlite3.connect(str(db))
        dst=sqlite3.connect(str(backup/db.name))
        try:
            src.backup(dst)
            check(dst.execute('PRAGMA integrity_check').fetchone()==('ok',),'Backup failed')
        finally:
            dst.close()
            src.close()
        for path,tmp in pending.items():os.replace(tmp,path)
        service('start')
        time.sleep(1)
        service('is-active')
        probe()
    except BaseException:
        for path in changes:shutil.copy2(backup/path.name,path)
        service('restart')
        print('Restored previous service code')
        raise
    print('Studio 0.4.6 OK')

if __name__=='__main__':
    main()
