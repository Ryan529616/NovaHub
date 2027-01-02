"""Local, disposable protocol tests. No user data, bridges or network models."""
import base64
import json
import os
import tempfile
import unittest
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from threading import Thread
from unittest.mock import patch
from community.serve import Store, Invalid, uid

class CommunityTests(unittest.TestCase):
    def setUp(self):
        cfg=patch.dict(os.environ,{'COMMUNITY_CHAT_URL':'','COMMUNITY_MODEL':'','COMMUNITY_API_KEY':''})
        cfg.start()
        self.addCleanup(cfg.stop)
        folder=tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.store=Store(Path(folder.name)/'test.sqlite3')
        self.owner=self.store.api('',{'op':'bootstrap'})['token']
        initial=self.call('sync')
        self.sid=initial['space']['id']
        self.other=initial['spaces'][1]['id']
        self.cid=initial['space']['channels'][0]['id']
        self.code=self.call('invite')['code']
        self.guest=self.call('join',code=self.code,name='Lin')['token']

    def call(self,op,token=None,**data):
        return self.store.api(token or self.owner,dict(op=op,**data))

    def post(self,body,token=None,**data):
        return self.call('message',token,body=body,channel=self.cid,**{'nonce':uid(),**data})

    def room(self):
        return self.call('sync')['space']['channels'][0]

    def test_bounds(self):
        with self.assertRaises(Invalid):
            self.call('bootstrap')
        with self.assertRaises(Invalid):
            self.call('join',code=self.code,name='X')
        self.assertEqual(len(self.call('sync',self.guest)['spaces']),1)
        for op in ('create','invite','channel','permission','poll','agent','layout','addTask','remove','revoke','move','pin'):
            with self.subTest(op=op),self.assertRaisesRegex(Invalid,'denied'):
                self.call(op,self.guest)
        with self.assertRaisesRegex(Invalid,'denied'):
            self.call('sync',self.guest,space=self.other)
        key=self.call('sync',self.guest)['user']['id']
        self.call('remove',person=key)
        with self.assertRaisesRegex(Invalid,'auth'):
            self.call('sync',self.guest)

    def test_local(self):
        before=len(self.room()['messages'])
        with self.assertRaisesRegex(Invalid,'denied'):
            self.post('@Nova',self.guest)
        self.call('permission',enabled=True)
        self.post('hello',self.guest,nonce='1')
        self.post('hello',self.guest,nonce='1')
        self.post('@all',self.guest)
        msgs=self.room()['messages']
        self.assertEqual(len(msgs),before+5)
        self.assertIn('hello',msgs[-3]['body'])
        self.assertEqual(msgs[-2]['kind'],'orbit')
        self.assertTrue(all(m['parent']==msgs[-4]['id'] for m in msgs[-3:]))

    def test_concurrent_messages(self):
        with ThreadPoolExecutor(max_workers=5) as pool:
            list(pool.map(lambda i:self.post('batch'+str(i),self.guest),range(10)))
        self.assertEqual(sum(m['body'].startswith('batch') for m in self.room()['messages']),10)

    def test_layout(self):
        s=self.call('sync')['space']
        new={**s['layout'],'side':'left','color':'rose','panels':['poll'],'view':'feed'}
        self.call('layout',base=s['layout'],layout=new,name='Test')
        with self.assertRaisesRegex(Invalid,'conflict'):
            self.call('layout',base=s['layout'],layout=new,name='Old')
        with self.assertRaises(Invalid):
            self.call('layout',base=new,layout={**new,'panels':['script']},name='Invalid')
        self.assertEqual(self.call('sync',self.guest)['space']['layout'],new)

    def test_vote(self):
        p=self.room()['poll']
        self.call('vote',self.guest,poll=p['id'],index=2,channel=self.cid)
        self.assertEqual(self.room()['poll']['counts'][2],1)
        self.assertNotIn('votes',self.room()['poll'])
        self.assertIsNone(self.room()['poll']['mine'])
        self.call('vote',self.guest,poll=p['id'],index=2,channel=self.cid)
        self.assertEqual(self.room()['poll']['counts'][2],0)

    def test_images(self):
        with self.assertRaises(Invalid):
            self.post('',image={'jpeg':'YWJj','palette':['#FFFFFF']})
        photo={'jpeg':base64.b64encode(b'\xff\xd8\xff\xff\xd9').decode(),'palette':['#FFFFFF']}
        self.post('@Pixel',image=photo)
        msgs=self.room()['messages']
        self.assertEqual(msgs[-1]['kind'],photo['palette'])
        k=msgs[-2]['image']['id']
        self.assertEqual(self.call('media',self.guest,id=k)['jpeg'],photo['jpeg'])
        with self.assertRaises(Invalid):
            self.call('media',space=self.other,id=k)

    def test_model_consent_and_scope(self):
        captured=[]
        class MockChat(BaseHTTPRequestHandler):
            def log_message(self,*a): pass
            def do_POST(self):
                captured.append(json.loads(self.rfile.read(int(self.headers['Content-Length']))))
                self.send_response(200)
                self.end_headers()
                self.wfile.write(b'{"choices":[{"message":{"content":"Local test reply"}}]}')
        with HTTPServer(('127.0.0.1',0),MockChat) as mock:
            thread=Thread(target=mock.serve_forever,daemon=True)
            thread.start()
            self.store.model.url=f'http://127.0.0.1:{mock.server_port}/v1/chat/completions'
            self.store.model.name='test'
            self.call('agent',agent=dict(name='Ada',behavior='model',icon='echo',description='Help'))
            a=self.call('sync')['space']['agents'][-1]
            self.call('permission',enabled=True)
            with self.assertRaises(Invalid):
                self.post('@Ada test')
            with self.assertRaises(Invalid):
                self.post('@Ada test',self.guest,confirm=a['id'])
            self.post('@all')
            self.assertFalse(captured)
            self.post('@Ada test',confirm=a['id'])
            self.assertEqual(captured,[{'model':'test','messages':[{'role':'system','content':'Help'},
                                                              {'role':'user','content':'@Ada test'}]}])
            self.assertEqual(self.room()['messages'][-1]['body'],'Local test reply')
            mock.shutdown()

if __name__=='__main__':
    unittest.main()

