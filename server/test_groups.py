from pathlib import Path
import tempfile,sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
import circle as c
from groups import Groups,ADD,PLAY,SIZE,MOVE,CREATE,DELETE
a,b,d='a'*64,'b'*64,'d'*64
loc='zone_xcs1_33'
def call(who,path='',obj=None,status=200,method='POST'):
    code,result=c.dispatch(method,'/api/rooms/groups'+path,obj,who)
    assert code==status,(path,code,status)
    return result
def manage(who,action,status=200,**kw):
    return call(who,obj=dict(action=action,nickname='观众',**kw),status=status)
with tempfile.TemporaryDirectory() as folder:
    db=str(Path(folder)/'test.db')
    c.GROUPS=Groups(db)
    call('',obj={'action':'list'},status=401)
    first=manage(a,'create',name='朋友')['groups'][0]
    g=first['id']
    path='/'+g+'/'+loc
    for n in range(4): manage(a,'create',name='group '+str(n))
    manage(a,'create',409,name='six')
    manage(b,'join',404,code='no')
    call(b,path+'/circle',{},403)
    join=manage(b,'join',code=first['code'])
    uid=join['uid']
    assert join['groups'][0]['code']=='' and not join['groups'][0]['rights']
    for n in range(6):
        x=manage(d,'create',name='other') if n<5 else manage(a,'list',id=next(t['id'] for t in manage(a,'list')['groups'] if t['id']!=g))
        manage(b,'join',code=next(t['code'] for t in x['groups'] if t['code']))
    assert len(manage(b,'list')['groups'])==7
    def grant(bits):manage(a,'grant',id=g,member=uid,rights=bits)
    manage(b,'grant',403,id=g,member=uid,rights=127)
    tv=dict(id='tv',scaleX=4,scaleY=2,positionX=1)
    call(a,path+'/tvs',tv)
    call(b,path+'/tvs',tv,403)
    msg=dict(cmd='add',event='1',url='https://example.org/1')
    call(b,path+'/circle',msg,403)
    grant(ADD|SIZE)
    assert call(b,path+'/circle',msg)['url']==msg['url']
    call(b,path+'/circle',dict(cmd='stop',seq=1,event='2'),403)
    call(b,path+'/tvs',dict(tv,positionX=2,bypassLock=True),403)
    call(b,path+'/tvs',dict(tv,scaleX=6))
    call(b,path+'/tvs/tv',None,403,'DELETE')
    call(d,'/'+g+'/batch/tvs',[loc],403)
    assert c.dispatch('POST','/api/rooms/batch/tvs',[loc])[1]==[]
    assert c.dispatch('POST','/api/rooms/'+loc+'/circle',dict(peer='f'*32))[1]['url']==''
    call(b,path+'/media',{},404)
    manage(b,'transfer',403,id=g,target='',screen='tv',location=loc)
    c.GROUPS.db.close()
    c.GROUPS=Groups(db)
    assert call(b,'/'+g+'/batch/tvs',[loc])[0]['scaleX']==6
    assert call(b,path+'/circle',{})['rights']==ADD|SIZE
    def roster(user):
        return manage(user,'list',id=g,version=4,location=loc)
    def details(user):
        return next(t for t in roster(user)['groups'] if t['id']==g)
    assert roster(b)['visible']==[g] and roster(d)['visible']==[]
    assert details(a)['members']==details(b)['members'] and len(details(b)['members'])==2
    assert details(b)['code']==first['code'] and details(b)['members'][0]['number'].isdigit()
    num=roster(b)['number']
    assert len(num)==8 and num!=roster(a)['number']
    from unittest.mock import patch
    with patch('groups.secrets.randbelow',side_effect=[int(num)-10000000,12345,54321]) as gen:
        assert roster('e'*64)['number']!=num and gen.call_count>=2
    c.GROUPS.db.close()
    c.GROUPS=Groups(db)
    assert roster(b)['number']==num
    manage(a,'rotate',400,id=g)
    manage(a,'transfer',id=g,target='',screen='tv',location=loc)
    assert call(b,path+'/circle',{})['screens']==[]
    public=c.dispatch('POST','/api/rooms/batch/tvs',[loc])[1]
    assert len(public)==1 and public[0]['id']!='tv'
    manage(a,'transfer',id='',target=g,screen=public[0]['id'],location=loc)
    assert not c.dispatch('POST','/api/rooms/batch/tvs',[loc])[1]
    manage(a,'kick',id=g,member=uid)
    call(b,path+'/circle',{},403)
    manage(b,'join',404,code=first['code'])
    assert roster(b)['visible']==[] and details(a)['blocked'][0]['number']==num
    manage(a,'unblock',id=g,member=uid)
    manage(b,'join',code=first['code'])
    assert roster(b)['number']==num and details(b)['rights']==0
    c.GROUPS.db.execute('DROP TABLE identities')
    c.GROUPS.db.close()
    c.GROUPS=Groups(db)
    assert len(details(b)['members'])==2
    print('PASS migration, stable roster, collision retry, discovery, fixed code and unblock')
    manage(a,'disband',id=g)
    manage(a,'create',name='replacement')
    c.GROUPS.db.close()
print('PASS invite, persistent groups, 5 created, 7 joined, server permissions, isolation, transfer, kick')
