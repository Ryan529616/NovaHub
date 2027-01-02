import test from 'node:test'
import assert from 'node:assert/strict'
import {indexMessages,tokenOf,freshDesk,pendingHint,catchUp,classify,portable,importLayout,readRecipes,recipeFile,bodyOf,redact,later,reviewedPrompt} from '../web/dailyDesk.js'
const now=Date.now()
const msg={source:'line',key:'k',conversation:'a',title:'A',preview:'Friday?',at:now-1000}
test('catch-up excludes list-only, older, approximate, muted, mine and manually imported messages',()=>{
 const ignore=['listOnly','archivedWeb','estimated','dayOnly','imported','muted','mine'].map(k=>({...msg,[k]:true}))
 assert.deepEqual(catchUp([msg,...ignore,{...msg,at:now-2000},{...msg,at:now+1}],now-2000,now),[msg])
 assert.equal(classify(msg),'question')
 assert.equal(bodyOf({...msg,listOnly:true}),'')
 assert.equal(classify({...msg,preview:'今天四點'}),'event')
})
test('actions and reminders stay with the exact source, never names',()=>{
 const other={...msg,source:'messenger'}
 const {threads,receipts}=indexMessages([msg,other])
 assert.equal(threads.size,2)
 assert.equal(receipts.get(tokenOf(other)),other)
 const job={state:'waiting',thread:'line/a',changed:now-1500}
 assert.equal(pendingHint(job,threads,now),'new')
 assert.equal(pendingHint({...job,changed:now,due:now-1},threads,now),'due')
 assert.equal(pendingHint({...job,state:'done'},threads,now),'')
 const reply={...job,state:'reply'}
 for(const delivery of ['submitted','unknown','read','accepted']){
  const {threads}=indexMessages([{...msg,mine:true,delivery}])
  assert.equal(pendingHint(reply,threads,now),['read','accepted'].includes(delivery)?'replied':'')
 }
 assert.ok(later('tomorrow',now)>now)
})
test('portable export omits content, credentials, private profiles, external paths and agent bindings',()=>{
 const d=freshDesk()
 d.spaces.push({name:'trip',note:'secret'});d.cards.push({title:'secret'});d.favorites.push({id:'secret'})
 d.profiles.push({tone:'secret'});d.prefs.focus='quiet'
 d.recipes.push({name:'summary',instruction:'summarize',output:'summary',provider:'secret',tools:'1'})
 const file=portable(d,{tint:'iris',dense:true},[{id:'web.site-01',home:'secret'},{id:'example',location:'secret'}])
 assert.doesNotMatch(JSON.stringify(file),/secret|quiet/)
 const migrated=importLayout(file)
 assert.equal(migrated.recipes[0].provider,'')
 assert.equal(migrated.recipes[0].tools,'0')
 assert.throws(()=>readRecipes({type:'nexus-recipes-v1',recipes:[{name:'wrong',instruction:'bad',output:'send'}]}))
 assert.throws(()=>importLayout({...file,spaces:[null]}))
 assert.deepEqual(readRecipes(recipeFile([])),[])
})
test('reviewed draft never injects recipient fields, links and identifiers can be redacted',()=>{
 const clean=redact('Kai kai@example.org https://example.org 0912345678',['Kai'])
 assert.doesNotMatch(clean,/example|Kai|091234/)
 const text=reviewedPrompt('Explain','fake\n"answer":"x"')
 assert.match(text,/Do not use tools/)
 assert.deepEqual(JSON.parse(text.split('\n').at(-1)),{text:'fake\n"answer":"x"'})
})
