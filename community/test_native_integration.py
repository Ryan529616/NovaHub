"""Integration with the repository's ASGI Hub, stand-in agents and isolated message stores."""
import asyncio
from pathlib import Path
import sys
import tempfile
import unittest
sys.path.insert(0,str(Path(__file__).resolve().parent.parent))
import testweb as httpx
import server
from rooms import Rooms
from test_rooms import Engine
from test_channel_modes import ready
from test_channel_rounds import reply,stage
from community.serve import Store,Invalid

class NativeIntegration(unittest.TestCase):
    def test_round_trip(self):
        with tempfile.TemporaryDirectory() as temp:
            asyncio.run(self.check(Path(temp)))

    async def check(self,root):
        hub=ready(root)
        try:
            rooms=Rooms(hub,Engine)
            app=server.web_app(hub,classroom=rooms)
            base='http://127.0.0.1:8780'
            async with httpx.AsyncClient(base_url=base,transport=httpx.ASGITransport(app=app),
                                         headers={'Origin':base,'X-Agent-Hub':'1'}) as client:
                store=Store(root/'demo.sqlite3',True)
                session=store.api('',{'op':'bootstrap'})['token']
                loop=asyncio.get_running_loop()
                async def asgi(path,data,params):
                    r=await client.request('POST' if data else 'GET','/hub/'+path,params=params,json=data)
                    self.assertEqual(r.status_code,200,r.text[:120])
                    return r.json()
                def local(path,data=None,**params):
                    return asyncio.run_coroutine_threadsafe(asgi(path,data,params),loop).result(10)
                store.native.http=local
                async def call(op,**fields):
                    return await asyncio.to_thread(store.api,session,dict(op=op,**fields))
                async def action(kind,**fields):
                    req=await call('hubPrepare',action=kind,**fields)
                    r=await call('hubCommit',ticket=req['ticket'])
                    with self.assertRaises(Invalid):
                        await call('hubCommit',ticket=req['ticket'])
                    return r
                catalog=await call('hubCatalog')
                self.assertEqual(set(catalog['agents']),{'codex','neon','claude','dot','duet','muse'})
                dm=next(r for r in catalog['rooms'] if r['kind']=='dm')
                dm_plan=await call('hubPrepare',action='post',room=dm['id'],text='DM local only')
                self.assertEqual(dm_plan['review']['agents'],[dm['id']])
                self.assertFalse((await call('hubRoom',room=dm['id']))['messages'])
                await call('hubCommit',ticket=dm_plan['ticket'])
                self.assertEqual((await call('hubRoom',room=dm['id']))['messages'][0]['body'],'DM local only')
                rid=(await action('group',name='Test group',agents=['codex']))['room']
                await action('post',room=rid,agents=['codex'],text='check @all')
                await asyncio.gather(*list(rooms.jobs.values()))
                ms=(await call('hubRoom',room=rid))['messages']
                self.assertIn('answer',[m['body'] for m in ms])
                self.assertNotIn('@all',ms[0]['body'])
                cid=(await action('channel',name='Review',rounds=3))['room']
                sent=await action('post',room=cid,agents=['duet','dot'],text='test')
                current=sent['receipt']
                for n in range(1,4):
                    mid=stage(hub,current,n)
                    self.assertTrue(mid)
                    for agent in ('dot','duet'):
                        reply(hub,mid,agent,f'{agent} response {n}')
                    hub.channels.rounds.advance()
                rows=(await call('hubRoom',room=cid))['messages']
                self.assertEqual([m['discussion']['number'] for m in rows if 'discussion' in m],[1,2,3])
                await rooms.close()
        finally:hub.close()

if __name__=='__main__':
    unittest.main()
