# Offline upgrade from Studio 0.4.0/0.4.1. Run with sudo python3 -I.
from pathlib import Path
from hashlib import sha256
import sqlite3, subprocess, shutil, time, os, urllib.request, json, secrets

def check(ok, message):
    if not ok:
        raise RuntimeError(message)

def patch(data):
    check(sha256(data).hexdigest()=='d5daaadad45b94a71762e42de89d8afa7750f654b72414e535ae10ab33bbffb2','Unexpected groups.py version, cancelled')
    lines=data.splitlines(True)
    updated=b''.join(line for i,line in enumerate(lines,1) if i not in (29,98,99,100,116,144,145,146))
    updated=updated.replace(b"('grant','kick')",b"('grant','kick','remove')")
    check(sha256(updated).hexdigest()=='6d2085c61b06af8184ce79cd0c486b13d21ca7068dcdc78906d232413aa284b1','Patch mismatch')
    compile(updated,'groups.py','exec')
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
        post(owner,'remove',id=g['id'],member=uid)
        check(not post(member,'list')['groups'],'Removal failed')
        joined=post(member,'join',code=g['code'])
        check(joined['uid']==uid and joined['groups'][0]['rights']==0,'Rejoin failed')
    finally:
        post(owner,'disband',id=g['id'])

def main():
    path=Path('/opt/xivcircle/groups.py')
    db=Path('/var/lib/xivcircle/groups.sqlite3')
    check(os.getuid()==0 and db.is_file() and not db.is_symlink() and not path.is_symlink(),'Check service paths and sudo')
    if sha256(path.read_bytes()).hexdigest()=='6d2085c61b06af8184ce79cd0c486b13d21ca7068dcdc78906d232413aa284b1':
        service('is-active')
        probe()
        print('Already updated, rejoin OK')
        return
    content=patch(path.read_bytes())
    service('is-active')
    backup=Path('/root')/('xivcircle-042-'+str(time.time_ns()))
    backup.mkdir(mode=0o700)
    print('Backup:',backup,flush=True)
    shutil.copy2(path,backup/path.name)
    tmp=path.with_name('groups.py.042-'+str(time.time_ns()))
    with tmp.open('xb') as out:
        out.write(content)
    tmp.chmod(0o644)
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
        os.replace(tmp,path)
        service('start')
        time.sleep(1)
        service('is-active')
        probe()
    except BaseException:
        shutil.copy2(backup/path.name,path)
        service('restart')
        print('Restored previous service code')
        raise
    print('Studio 0.4.2 OK - removal and immediate rejoin verified')

if __name__=='__main__':
    main()
