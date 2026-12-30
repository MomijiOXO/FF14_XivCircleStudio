"""Persistent watch groups. All calls run under circle.LOCK."""
import hashlib
import json
import math
import re
import secrets
import sqlite3
import time
import uuid

ADD, PLAY, CREATE, MOVE, SIZE, DELETE, STYLE = (1,2,4,8,16,32,64)
ALL = 127
FIELDS = {
    MOVE: ('positionX','positionY','positionZ','rotationX','rotationY','rotationZ'),
    SIZE: ('scaleX','scaleY','scaleAspectMode'),
    STYLE: ('opacity','isProjectorMode','screensaverColorR','screensaverColorG',
            'screensaverColorB','screensaverStyle','idleBrandingUrl','visualEffectMode',
            'effectIntensity','effectSpeed')
}
ACTIONS = {'add':ADD, **dict.fromkeys(('pause','resume','next','stop','seek','remove','retry','clear'),PLAY)}
SCHEMA = """
PRAGMA foreign_keys=ON;
CREATE TABLE IF NOT EXISTS clubs(id TEXT PRIMARY KEY, name TEXT, owner TEXT, code TEXT UNIQUE);
CREATE INDEX IF NOT EXISTS mine ON clubs(owner);
CREATE TABLE IF NOT EXISTS members(g TEXT REFERENCES clubs ON DELETE CASCADE, uid TEXT,
    nickname TEXT, rights INTEGER, PRIMARY KEY(g,uid));
CREATE INDEX IF NOT EXISTS joined ON members(uid);
CREATE TABLE IF NOT EXISTS identities(uid TEXT PRIMARY KEY, number TEXT UNIQUE NOT NULL);
CREATE TABLE IF NOT EXISTS blocked(g TEXT REFERENCES clubs ON DELETE CASCADE, uid TEXT, PRIMARY KEY(g,uid));
CREATE TABLE IF NOT EXISTS screens(g TEXT REFERENCES clubs ON DELETE CASCADE, loc TEXT,
    id TEXT, body TEXT, PRIMARY KEY(g,loc,id));
"""
def location(k):
    return isinstance(k,str) and len(k)<=256 and k.startswith(('house_xcs1_','zone_xcs1_','island_xcs1_'))

def invite():
    return ''.join(secrets.choice('ABCDEFGHJKLMNPQRSTUVWXYZ23456789') for _ in range(12))

def clean(s):
    return isinstance(s,str) and 0<len(s.strip())<=32 and s.isprintable() and '#' not in s and '%' not in s

class Groups:
    def __init__(self,path):
        self.db=sqlite3.connect(path,check_same_thread=False)
        self.db.row_factory=sqlite3.Row
        self.db.executescript(SCHEMA)
        with self.db:
            for row in self.db.execute('SELECT DISTINCT uid FROM members').fetchall():
                self.number(row[0])

    def number(self,u):
        row=self.one('SELECT number FROM identities WHERE uid=?',u)
        if row:return row[0]
        for _ in range(64):
            number=str(10000000+secrets.randbelow(90000000))
            if self.db.execute('INSERT OR IGNORE INTO identities VALUES(?,?)',(u,number)).rowcount:
                return number
        raise RuntimeError('Member number allocation failed')

    def one(self,sql,*args):
        return self.db.execute(sql,args).fetchone()

    def role(self,g,u):
        return self.one('SELECT owner,rights FROM clubs JOIN members ON g=id WHERE g=? AND uid=?',g,u)

    def listing(self,u,selected=''):
        items=[]
        for row in self.db.execute('SELECT id,name,owner,code,rights FROM clubs JOIN members ON g=id WHERE uid=? ORDER BY name,id',(u,)):
            own=row['owner']==u
            item=dict(id=row['id'],name=row['name'],owner=own,rights=row['rights'],code='',members=[])
            if own and selected==row['id']:
                item['code']=row['code']
                item['members']=[dict(r) for r in self.db.execute(
                    'SELECT uid,nickname,rights FROM members WHERE g=? AND uid<>? ORDER BY nickname,uid',(selected,u))]
            items.append(item)
        return 200,dict(groups=items,selected=selected,uid=u)

    def manage(self,u,msg,rooms,sessions,now):
        cmd=msg.get('action')
        g=msg.get('id','')
        nickname=msg.get('nickname','')
        if not isinstance(g,str): return 400,None
        if cmd=='list':
            status,result=self.listing(u,g)
            if msg.get('version')==4:
                loc=msg.get('location')
                result.update(version=4,number=self.number(u),visible=[])
                if location(loc):
                    result['visible']=[r[0] for r in self.db.execute(
                        'SELECT DISTINCT g FROM members JOIN screens USING(g) WHERE uid=? AND loc=?',(u,loc))]
                for item in result['groups']:
                    item['code']=self.one('SELECT code FROM clubs WHERE id=?',item['id'])[0]
                    if item['id']!=g:continue
                    item['members']=[dict(r) for r in self.db.execute(
                        'SELECT uid,number,nickname,rights FROM members JOIN identities USING(uid) WHERE g=? ORDER BY number',(g,))]
                    owner=self.role(g,u)['owner']
                    for m in item['members']:m['owner']=m['uid']==owner
                    if item['owner']:
                        item['blocked']=[dict(r) for r in self.db.execute(
                            'SELECT uid,number FROM blocked JOIN identities USING(uid) WHERE g=?',(g,))]
            return status,result
        if cmd in ('create','join'):
            if not clean(nickname): return 400,None
            if cmd=='create':
                name=msg.get('name')
                if not clean(name): return 400,None
                if self.one('SELECT count(*) FROM clubs WHERE owner=?',u)[0]>=5: return 409,None
                g=uuid.uuid4().hex
                self.db.execute('INSERT INTO clubs VALUES(?,?,?,?)',(g,name.strip(),u,invite()))
            else:
                code=msg.get('code')
                if not isinstance(code,str): return 400,None
                row=self.one('SELECT id FROM clubs WHERE code=?',code.strip().upper())
                if not row: return 404,None
                g=row[0]
                if self.one('SELECT 1 FROM blocked WHERE g=? AND uid=?',g,u):return 404,None
            self.number(u)
            self.db.execute('INSERT INTO members VALUES(?,?,?,?) ON CONFLICT(g,uid) DO UPDATE SET nickname=excluded.nickname',
                            (g,u,nickname.strip(),ALL if cmd=='create' else 0))
            return self.listing(u,g)
        if cmd=='transfer':
            return self.transfer(u,g,msg,rooms,now)
        role=self.role(g,u)
        if not role: return 403,None
        own=role['owner']==u
        if cmd=='leave' and not own:
            self.db.execute('DELETE FROM members WHERE g=? AND uid=?',(g,u))
            return self.listing(u)
        if not own: return 403,None
        if cmd=='disband':
            self.db.execute('DELETE FROM clubs WHERE id=?',(g,))
            for key in list(sessions):
                if isinstance(key,tuple) and key[0]==g: del sessions[key]
            return self.listing(u)
        if cmd in ('grant','kick'):
            who=msg.get('member')
            if not isinstance(who,str) or who==u or not self.role(g,who): return 400,None
            if cmd=='grant':
                mask=msg.get('rights')
                if type(mask)!=int or not 0<=mask<=ALL: return 400,None
                self.db.execute('UPDATE members SET rights=? WHERE g=? AND uid=?',(mask,g,who))
            else:
                self.db.execute('DELETE FROM members WHERE g=? AND uid=?',(g,who))
                self.db.execute('INSERT OR IGNORE INTO blocked VALUES(?,?)',(g,who))
        elif cmd=='unblock' and isinstance(msg.get('member'),str):
            self.db.execute('DELETE FROM blocked WHERE g=? AND uid=?',(g,msg['member']))
        else:return 400,None
        return self.listing(u,g)

    def screens(self,g,k):
        return [json.loads(r[0]) for r in self.db.execute('SELECT body FROM screens WHERE g=? AND loc=?',(g,k))]

    def write(self,g,k,tv):
        self.db.execute('INSERT OR REPLACE INTO screens VALUES(?,?,?,?)',(g,k,tv['id'],json.dumps(tv,allow_nan=False)))

    def transfer(self,u,g,msg,rooms,now):
        dst,k,i=msg.get('target'),msg.get('location'),msg.get('screen')
        if not isinstance(dst,str) or dst==g or not location(k) or not isinstance(i,str): return 400,None
        for scope in (g,dst):
            if scope:
                role=self.role(scope,u)
                if not role or role['owner']!=u: return 403,None
        public=rooms.get(k,{}).get('tvs',{})
        src=self.screens(g,k) if g else public.values()
        tv=next((dict(x) for x in src if x['id']==i),None)
        if not tv: return 404,None
        if len(self.screens(dst,k) if dst else public)>=8: return 409,None
        tv.update(id=str(uuid.uuid4()),lastUpdated=now(),ownerId='',bypassLock=False,isLocked=False)
        if g: self.db.execute('DELETE FROM screens WHERE g=? AND loc=? AND id=?',(g,k,i))
        if dst: self.write(dst,k,tv)
        self.db.commit()
        if not g: del public[i]
        if not dst:
            room=rooms.setdefault(k,dict(tvs={}))
            room['updated']=time.monotonic()
            room['tvs'][tv['id']]=tv
        return self.listing(u,dst)

    def handle(self,method,path,msg,token,rooms,sessions,session,now):
        if not isinstance(token,str) or not re.fullmatch('[0-9a-f]{64}',token): return 401,None
        u=hashlib.sha256(token.encode()).hexdigest()
        with self.db:
            if not path and method=='POST' and isinstance(msg,dict):
                return self.manage(u,msg,rooms,sessions,now)
            if len(path) not in (3,4): return 404,None
            g,k,kind=path[:3]
            role=self.role(g,u)
            if not role: return 403,None
            rights=role['rights']
            if path[1:]==['batch','tvs'] and method=='POST':
                if not isinstance(msg,list) or len(msg)>128 or not all(map(location,msg)):return 400,None
                return 200,[tv for loc in dict.fromkeys(msg) for tv in self.screens(g,loc)]
            if not location(k):return 404,None
            if kind=='circle' and method=='POST' and isinstance(msg,dict):
                cmd=msg.get('cmd') or ''
                if not isinstance(cmd,str):return 400,None
                if cmd not in ('','leave','ended') and not rights&ACTIONS.get(cmd,0): return 403,None
                # Playback peers cannot impersonate members by submitting their ID.
                msg=dict(msg,peer=u[:32])
                if not rights&PLAY:
                    msg['length']=0
                    if cmd=='ended': msg['cmd']=''
                code,state=session((g,k),msg,time.monotonic())
                if code==200: state.update(screens=self.screens(g,k),rights=rights)
                return code,state
            if kind!='tvs':return 404,None
            if method=='GET' and len(path)==3:return 200,self.screens(g,k)
            if method=='DELETE' and len(path)==4:
                if not rights&DELETE: return 403,None
                self.db.execute('DELETE FROM screens WHERE g=? AND loc=? AND id=?',(g,k,path[3]))
                return 200,True
            if method!='POST' or len(path)!=3 or not isinstance(msg,dict):return 400,None
            data={key[:1].lower()+key[1:]:v for key,v in msg.items()}
            i=data.get('id')
            if not isinstance(i,str) or not re.fullmatch('[A-Za-z0-9_-]{1,100}',i): return 400,None
            rows=self.screens(g,k)
            tv=next((x for x in rows if x['id']==i),None)
            new=tv is None
            if new:
                if not rights&CREATE:return 403,None
                if len(rows)>=8:return 409,None
                tv=dict(id=i,locationKey=k,ownerId='',isLocked=False)
            elif not rights&(MOVE|SIZE|STYLE):return 403,None
            for mask,fields in FIELDS.items():
                for field in fields:
                    if field not in data:continue
                    v=data[field]
                    if field=='idleBrandingUrl':
                        if not isinstance(v,str) or len(v)>4096:return 400,None
                    elif field=='isProjectorMode':
                        if type(v)!=bool:return 400,None
                    elif type(v) not in (float,int) or not math.isfinite(v) or abs(v)>1000000:return 400,None
                    if (new and mask!=STYLE) or rights&mask:tv[field]=v
                    elif mask!=STYLE and not math.isclose(v,tv.get(field,0),abs_tol=0.00001):return 403,None
            tv['lastUpdated']=now()
            self.write(g,k,tv)
            return 200,tv
