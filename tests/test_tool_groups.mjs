import test from 'node:test'
import assert from 'node:assert/strict'
import {groupTitles,toolGroups} from '../web/toolGroups.js'
test('one line per server, built-in tools stay single',()=>{
  const info={calc:{title:'計算機'},'docs.find':{own:true,provider:'文件'},'docs.v1.read':{own:true,provider:'文件'},'ee.search':{own:true,provider:'EE'}}
  const keys=['calc','docs.find','ee.search','docs.v1.read']
  assert.deepEqual(toolGroups(keys,info).map(g=>[g.id,g.title,g.keys]),[['calc','計算機',['calc']],['docs','文件',['docs.find','docs.v1.read']],['ee','EE',['ee.search']]])
  assert.equal(groupTitles(keys,info,{calc:'算式'}),'算式、文件、EE')
  assert.deepEqual(toolGroups(undefined),[])
})
