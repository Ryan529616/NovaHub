import test from 'node:test'
import assert from 'node:assert/strict'
import {makeDraft,receiptText,maxSelection,calendarFile,localStamp} from '../web/socialAssist.js'

const row={source:'instagram',key:'opaque-id',title:'Jamie',conversation:'room-identifier',preview:'short',
  igBody:'What time?\n"Please, call me." ',avatar:'unrelated-image'}
test('only chosen text enters the draft, oldest first, sender names opt in',()=>{
  const second={...row,key:'recent',igBody:'Meeting next week'}
  const compose=names=>makeDraft([second,row],'plans',true,names)
  const question=compose(false)
  assert.match(question,/plans, dates/)
  assert.doesNotMatch(question,/Jamie|opaque-id|unrelated-image|room-identifier/)
  assert.deepEqual(question.split('\n').slice(-2).map(x=>JSON.parse(x)),[{text:row.igBody.trim()},{text:second.igBody}])
  assert.match(compose(true),/"sender":"Jamie"/)
  assert.equal(makeDraft([],'reply',false,false),'')
  assert.equal(makeDraft(Array(maxSelection+1).fill(row),'reply',false,false),'')
  assert.match(makeDraft([row],'reply',false,false),/回覆/)
  assert.match(makeDraft([row],'summary',true,false),/Summarize/)
  assert.equal(receiptText({source:'instagram',preview:'3 new messages',igSummaryCount:3}),'')
})

test('calendar exports local minutes as UTC and escapes text without injecting invitations or additional events',()=>{
  const input={title:'會議，💬'.repeat(26),location:'2F, A;B\\C',notes:'First\r\nATTENDEE:someone\rBEGIN:VEVENT\nEND:VCALENDAR',
    start:'2027-03-01T23:45',end:'2027-03-02T00:30'}
  const when=new Date(2027,2,1,23,45)
  assert.equal(localStamp(input.start),+when)
  const file=calendarFile(input)
  assert.ok(file.endsWith('END:VCALENDAR\r\n')&&!file.includes('\uFFFD'))
  assert.ok(file.split('\r\n').every(line=>Buffer.byteLength(line)<=75))
  const unfolded=file.replaceAll('\r\n ','')
  assert.ok(unfolded.includes('DTSTART:'+when.toISOString().slice(0,19).replace(/[-:]/g,'')+'Z\r\n'))
  assert.ok(unfolded.includes('SUMMARY:'+input.title+'\r\n'))
  assert.ok(unfolded.includes('LOCATION:2F\\, A\\;B\\\\C\r\n'))
  assert.ok(unfolded.includes('DESCRIPTION:First\\nATTENDEE:someone\\nBEGIN:VEVENT\\nEND:VCALENDAR\r\n'))
  assert.equal(unfolded.match(/^BEGIN:VEVENT/gm).length,1)
  assert.doesNotMatch(unfolded,/^(ATTENDEE|ORGANIZER|METHOD):/m)
  assert.throws(()=>calendarFile({...input,title:' '}),RangeError)
  assert.throws(()=>calendarFile({...input,start:input.end}),RangeError)
  assert.throws(()=>calendarFile({...input,start:'2027-02-29T23:45'}),RangeError)
})
