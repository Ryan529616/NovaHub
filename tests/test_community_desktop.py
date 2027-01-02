"""Exercise the installed owner route in an isolated Hub with the native adapter disabled."""
import asyncio
import sqlite3
import testweb as httpx
import pytest
from community.serve import Store, Invalid
from community.desktop import CommunityOwner

from hub import Hub, uid
from server import web_app


def test_desktop_community(tmp_path):
    async def scenario():
        h = Hub(tmp_path)
        with h.db:
            h.insert(uid(), 'lounge', 'me', 'kept private', 'group')
        before = h.db.execute('select * from messages order by seq').fetchall()
        app = web_app(h)
        origin = 'http://127.0.0.1:8780'
        route = '/hub/community'
        headers = {'origin': origin, 'x-agent-hub': '1', 'x-community-window': 'desktop-tab-123'}
        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url=origin, headers=headers) as client:
            for extra in ({'origin': 'https://example.org'}, {'x-community-window': ''},
                          {'authorization': 'Bearer visitor'}, {'x-agent-hub': ''}, {'sec-fetch-site': 'cross-site'}):
                assert (await client.post(route, json={'op': 'sync'}, headers=extra)).status_code == 403
            assert not (tmp_path / 'community').exists()
            for op in ('bootstrap', 'login', 'join', 'logout', 'hubCatalog'):
                assert (await client.post(route, json={'op': op})).status_code == 403
            res = await client.post(route, json={'op': 'sync'})
            assert res.status_code == 200
            view = res.json()
            assert view['user']['operator'] and not view['native']
            assert 'token' not in view and len(view['spaces']) == 1 and 'kept private' not in res.text
            assert not view['space']['examples'] and not view['space']['agents']
            assert not view['space']['channels'][0]['messages']
            assert (await client.post(route, json={'op': 'rename', 'name': 'Studio Owner'})).status_code == 200
            second = await client.post(route, json={'op': 'sync'}, headers={'x-community-window': 'desktop-tab-234'})
            assert second.json()['user']['name'] == 'Studio Owner'
        with sqlite3.connect(tmp_path / 'community' / 'community.sqlite3') as db:
            assert db.execute('select count(*) from sessions').fetchone()[0] == 0
        assert before == h.db.execute('select * from messages order by seq').fetchall()
    asyncio.run(scenario())


def test_another_local_page_cannot_open_anything(tmp_path):
    async def scenario():
        app = web_app(Hub(tmp_path))
        headers = {'referer':'http://127.0.0.1:18964/', 'sec-fetch-site':'same-site',
                   'sec-fetch-mode':'navigate', 'sec-fetch-dest':'document', 'x-agent-hub':'1'}
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app),
                                     base_url='http://127.0.0.1:8780', headers=headers) as client:
            for path in ('/','/hub/state','/events','/?room=test'):
                assert (await client.get(path)).status_code == 403
            assert (await client.post('/hub/community',json={'op':'sync'})).status_code == 403
    asyncio.run(scenario())


def test_preview_upgrade_and_invitation_isolation(tmp_path):
    path = tmp_path / 'community.sqlite3'
    preview = Store(path)
    old = preview.api('', {'op':'bootstrap'})['token']
    initial = preview.api(old, {'op':'sync'})
    assert len(initial['spaces']) == 3
    samples = {s['id'] for s in initial['spaces']}
    owner = CommunityOwner(tmp_path)
    home = owner.dispatch('owner-window', {'op':'sync'})
    assert len(home['spaces']) == 1 and home['space']['id'] not in samples
    assert not home['space']['examples'] and not home['space']['agents']
    assert all(not c['messages'] and not c['poll'] and not c['tasks'] for c in home['space']['channels'])
    with sqlite3.connect(path) as db:
        assert {r[0] for r in db.execute('select sid from desktop_samples')} == samples
        assert db.execute('select count(*) from spaces').fetchone()[0] == 4
    with pytest.raises(Invalid):
        owner.dispatch('owner-window', {'op':'sync','space':initial['space']['id']})
    owner.dispatch('owner-window', {'op':'rename','name':'Owner'})
    assert len(owner.dispatch('owner-window', {'op':'sync'})['spaces']) == 1
    guest = Store(path, desktop=True)
    with pytest.raises(Invalid):
        guest.api(old, {'op':'sync'})
    with pytest.raises(Invalid):
        guest.api('', {'op':'bootstrap'})
    invite = owner.dispatch('owner-window', {'op':'invite','space':home['space']['id']})
    visitor = guest.api('', {'op':'join','name':'Visitor','code':invite['code']})
    view = guest.api(visitor['token'], {'op':'sync'})
    assert view['space']['id'] == home['space']['id']
    assert not view['native'] and not view['user']['operator'] and not view['providers']
    with pytest.raises(Invalid):
        guest.api(visitor['token'], {'op':'hubCatalog'})

