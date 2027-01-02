import test from 'node:test'
import assert from 'node:assert/strict'
import {createHash} from 'node:crypto'
import {qr,qrPath} from '../web/qr.js'
// OpenCV read codes of all ten sizes back correctly. These two stand for them, so a later change shows up here.
const seen={'https://desktop.fixture.ts.net:9445':'7edaa4ec10e7a8106a92c804',['https://'+'a'.repeat(120)+'.example.org']:'a8c98a123a1d1ce18257dbf3'}
test('the drawn codes are the ones that were read back',()=>{
  for(const [text,hash] of Object.entries(seen))assert.equal(createHash('sha256').update(qr(text).map(r=>r.join('')).join('\n')).digest('hex').slice(0,24),hash)
  assert.equal(qr('x'.repeat(213)).length,57)
  assert.throws(()=>qr('x'.repeat(214)))
})
test('the drawing has an empty border',()=>{
  const {size,path}=qrPath('https://example.org')
  assert.equal(size,qr('https://example.org').length+8)
  assert.ok(path.startsWith('M4 4h7v1h-7z'))
})
