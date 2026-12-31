# Offline upgrade from Studio 0.4.0 through 0.4.2. Run with sudo python3 -I.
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
        if version=='f43c387e950fcec77318e990d517474316f889ccd0a069131fbf08f46fc1e871':return data
        if version=='cb8a7f0805b63c5c8bd499d7dad3636af120a79d48c7e2bd7526a829e40158dd':
            lines[165:166]=[b'        pos=position(),length=s["length"],note=note,canPlayNow=True,screens=list(ROOMS.get(key,{}).get("tvs",{}).values()))\n']
            lines[148:148]=[b'        elif cmd=="playNow":\n', b'            url=msg.get("url")\n', b'            if not same or url not in s["queue"]:\n', b'                note="\xe6\x92\xad\xe6\x94\xbe\xe5\x86\x85\xe5\xae\xb9\xe6\x88\x96\xe5\xbe\x85\xe6\x92\xad\xe5\x88\x97\xe8\xa1\xa8\xe5\xb7\xb2\xe5\x8f\x98\xe5\x8c\x96\xef\xbc\x8c\xe8\xaf\xb7\xe9\x87\x8d\xe6\x96\xb0\xe9\x80\x89\xe6\x8b\xa9"\n', b'            else:\n', b'                s["queue"].remove(url)\n', b'                select(url)\n', b'                note="\xe5\xb7\xb2\xe5\x88\x87\xe6\x8d\xa2\xef\xbc\x8c\xe7\xad\x89\xe5\xbe\x85\xe6\x88\x90\xe5\x91\x98\xe5\xb0\xb1\xe7\xbb\xaa"\n']
        updated=b''.join(lines)
        check(sha256(updated).hexdigest()=='f43c387e950fcec77318e990d517474316f889ccd0a069131fbf08f46fc1e871','Unsupported version or patch mismatch: '+name)
        compile(updated,name,'exec')
        return updated
    if name=='groups.py':
        if version=='3d0d39b6acdd1ff64537d12f3a59393a1f4df12def4afd08d290fa3dd406acf9':return data
        if version=='d5daaadad45b94a71762e42de89d8afa7750f654b72414e535ae10ab33bbffb2':
            lines[143:146]=[]
            lines[134:135]=[b"        if cmd in ('grant','kick','remove'):\n"]
            lines[115:116]=[]
            lines[97:100]=[]
            lines[28:29]=[]
            lines[19:20]=[b"ACTIONS = {'add':ADD, **dict.fromkeys(('pause','resume','next','playNow','stop','seek','remove','retry','clear'),PLAY)}\n"]
        if version=='6d2085c61b06af8184ce79cd0c486b13d21ca7068dcdc78906d232413aa284b1':
            lines[19:20]=[b"ACTIONS = {'add':ADD, **dict.fromkeys(('pause','resume','next','playNow','stop','seek','remove','retry','clear'),PLAY)}\n"]
        updated=b''.join(lines)
        check(sha256(updated).hexdigest()=='3d0d39b6acdd1ff64537d12f3a59393a1f4df12def4afd08d290fa3dd406acf9','Unsupported version or patch mismatch: '+name)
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
        def command(cmd,url):
            data=json.dumps(dict(cmd=cmd,url=url,seq=1,event=secrets.token_hex(16))).encode()
            req=urllib.request.Request('http://127.0.0.1:17826/api/rooms/groups/'+g['id']+'/zone_xcs1_043probe/circle',data,
                {'Content-Type':'application/json','X-Circle-Key':owner})
            with http.open(req,timeout=5) as resp:return json.load(resp)
        command('add','https://example.org/a')
        command('add','https://example.org/b')
        result=command('playNow','https://example.org/b')
        check(result['url']=='https://example.org/b' and not result['queue'],'Immediate play failed')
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
        print('Studio 0.4.3 OK')
        return
    backup=Path('/root')/('xivcircle-043-'+str(time.time_ns()))
    backup.mkdir(mode=0o700)
    print('Backup:',backup,flush=True)
    pending={}
    for path,content in changes.items():
        shutil.copy2(path,backup/path.name)
        tmp=path.with_name(path.name+'.043-'+str(time.time_ns()))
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
    print('Studio 0.4.3 OK')

if __name__=='__main__':
    main()
