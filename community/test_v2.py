import json
import sqlite3
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from secrets import token_hex
from community.serve import Invalid, Store
from community import providers
from community.native import OriginalHub

class CommunityV2(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.path=Path(self.tmp.name)/'qa.sqlite3'
        self.s=Store(self.path)
        self.host=self.s.api('',dict(op='bootstrap'))['token']
        self.sid=self.req('sync')['space']['id']
        self.room=self.req('sync')['space']['channels'][0]['id']
        self.password=token_hex(16)
        self.alex=self.join('alex')
        self.sky=self.join('sky')

    def req(self,op,token=None,**fields):
        return self.s.api(token or self.host,dict(op=op,**fields))
    def join(self,name):
        code=self.req('invite')['code']
        return self.req('join',name=name,code=code,handle=name,password=self.password)['token']
    def test_login(self):
        with self.assertRaises(Invalid):
            self.req('login',handle='alex',password=token_hex(10))
        self.req('logout',self.alex)
        with self.assertRaises(Invalid): self.req('sync',self.alex)
        self.s=Store(self.path)
        key=self.req('login',handle='alex',password=self.password)['token']
        self.assertEqual(self.req('sync',key)['user']['handle'],'alex')
        new=token_hex(20)
        key2=self.req('register',key,handle='alex',password=new,current=self.password)['token']
        with self.assertRaises(Invalid): self.req('sync',key)
        with self.assertRaises(Invalid): self.req('login',handle='alex',password=self.password)
        self.assertEqual(self.req('sync',key2)['user']['role'],'member')

    def test_role_matrix(self):
        alex=self.req('sync',self.alex)['user']['id']
        for role in ('reader','member','moderator','admin'):
            self.req('role',person=alex,role=role)
            for op,allowed in [('channel',role=='admin'),('addTask',role in ('admin','moderator')),
                               ('message',role!='reader'),('invite',role=='admin'),('providers',False),
                               ('hubCatalog',False),('permission',False),('agent',False)]:
                data=dict(channel=self.room,body='msg',nonce=token_hex(10),text='task',name='staff')
                if allowed:
                    self.req(op,self.alex,**data)
                else:
                    with self.assertRaisesRegex(Invalid,'denied'):
                        self.req(op,self.alex,**data)
        with self.assertRaisesRegex(Invalid,'denied'):
            self.req('role',self.alex,person=self.req('sync')['user']['id'],role='reader')

    def test_private_chat(self):
        self.req('requestFriend',self.alex,handle='sky')
        with self.assertRaises(Invalid): self.req('direct',self.alex,handle='sky',body='no')
        with self.assertRaises(Invalid): self.req('acceptFriend',self.alex,handle='sky')
        self.req('acceptFriend',self.sky,handle='alex')
        self.req('direct',self.alex,handle='sky',body='private-sentinel')
        self.assertEqual(self.req('chat',self.sky,handle='alex')['messages'][0]['body'],'private-sentinel')
        self.assertNotIn('private-sentinel',json.dumps(self.req('sync')))
        self.req('unfriend',self.sky,handle='alex')
        with self.assertRaises(Invalid): self.req('chat',self.alex,handle='sky')

    def test_spaces(self):
        sid2=self.req('create',self.alex,name='Other',layout=self.req('sync')['space']['layout'])['space']
        self.assertNotIn(sid2,[s['id'] for s in self.req('sync')['spaces']])
        with self.assertRaises(Invalid): self.req('sync',space=sid2)
        with self.assertRaises(Invalid): self.req('providers',self.alex,space=sid2)
        code=self.req('invite',self.alex,space=sid2)['code']
        self.req('join',code=code,handle='sky',password=self.password,existing=True)
        self.assertEqual(len(self.req('sync',self.sky)['spaces']),2)
        self.req('remove',person=self.req('sync',self.sky)['user']['id'])
        self.assertEqual(self.req('sync',self.sky)['space']['id'],sid2)
        with self.assertRaises(Invalid):self.req('sync',self.sky,space=self.sid)

    def test_canvas(self):
        old=self.req('sync')['space']['layout']
        tiles=[dict(key='stream',w=7,h=9,x=0,y=0),dict(key='people',w=5,h=4,x=7,y=0)]
        for bad in [dict(x=4),dict(w=7),dict(key='stream'),dict(y=100),dict(x=False),dict(key='iframe'),dict(h=-1)]:
            with self.assertRaises(Invalid):
                self.req('layout',base=old,layout={**old,'canvas':[tiles[0],{**tiles[1],**bad}]},name='Invalid')
        self.req('layout',base=old,layout={**old,'canvas':tiles},name='Test')
        self.assertEqual(self.req('sync',self.alex)['space']['layout']['canvas'],tiles)

    def test_connections(self):
        secret=token_hex(18)
        conn=dict(name='Cloud',model='fixture',endpoint='openai')
        p=self.req('saveProvider',secret=secret,**conn)['items'][0]
        self.assertNotIn(secret,json.dumps(p))
        with self.assertRaises(Invalid): self.req('saveProvider',**dict(conn,endpoint='intranet'))
        self.req('agent',agent=dict(name='Sample',icon='pixel',description='Help',behavior='model',provider=p['id']))
        a=self.req('sync')['space']['agents'][-1]
        self.assertNotIn(secret,json.dumps(self.req('sync')))
        base=dict(channel=self.room,nonce=token_hex(8),confirm=a['id'],provider=p['id'],body='@Sample test',revision=p['revision'],prompt='Help')
        with self.assertRaises(Invalid): self.req('message',self.alex,**base)
        self.req('saveProvider',**conn,id=p['id'],revision=1)
        with self.assertRaisesRegex(Invalid,'conflict'): self.req('message',**base)
        with patch.object(providers,'call',return_value={'choices':[{'message':{'content':'Local OK'}}]}) as sent:
            self.req('message',**dict(base,revision=2))
            self.assertEqual(sent.call_args.args[2]['Authorization'],'Bearer '+secret)
        with self.assertRaisesRegex(Invalid,'inuse'): self.req('deleteProvider',id=p['id'],revision=2)
        self.req('agent',agent=dict(a,behavior='brief'))
        self.assertFalse(self.req('deleteProvider',id=p['id'],revision=2)['items'])

    def test_hub_permissions(self):
        self.s.native=OriginalHub()
        with patch.object(self.s.native,'http',side_effect=AssertionError('no calls')):
            for op in ('hubRoom','hubCatalog','hubPrepare','hubCommit'):
                with self.assertRaises(Invalid):self.req(op,self.sky)

    def test_upgrade(self):
        with self.s.tx() as db:
            db.execute('DELETE FROM membership')
            db.execute('PRAGMA user_version=0')
        self.s=Store(self.path)
        self.assertEqual(len(self.req('sync')['spaces']),3)
        self.assertEqual(self.req('sync',self.sky)['user']['role'],'member')
        self.assertEqual(self.req('sync',self.sky)['space']['channels'][0]['id'],self.room)

if __name__=='__main__':
    unittest.main()

