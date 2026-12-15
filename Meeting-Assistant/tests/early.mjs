import fs from 'node:fs'
import assert from 'node:assert/strict'
import { MeetingTurns } from '../web/utils/meetingTurns.ts'
import { Captions } from '../web/utils/captions.ts'
const rows = await (await fetch(process.env.MEETING_TEST_URL+'api/meetings/library')).json()
const chunks = new Captions('',Date.now()), turns = new MeetingTurns()
let first, final, updates=0
for(const event of fs.readFileSync(process.argv[2],'utf8').trim().split('\n').map(JSON.parse)){
  if(event.type!=='caption')continue
  updates++
  const lines=chunks.update(event).split('\n')
  turns.accept(lines.at(-1),lines.at(-2)||'',rows,event.seconds*1000)
  if(!first && turns.history.some(x=>x.phase==='local'&&x.matches.length))first=event.seconds
  if(event.final)final=event.seconds
}
console.log({updates,first,final,questions:turns.history.map(x=>[x.phase,x.matches[0]?.content.question])})
assert.ok(first<final)
assert.equal(turns.history.length,1)

