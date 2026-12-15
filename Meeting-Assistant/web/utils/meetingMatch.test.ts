import assert from 'node:assert/strict'
import test from 'node:test'
import { mergeTranscript, quickReply, rank, speech } from './meetingMatch.ts'
import type { Answer } from '../types/meeting'

test('半句命中，同题不同条件都保留', () => {
  const rows: Answer[] = ['客户看重配送', '客户担心切换'].map(
    (condition, i) => ({
      id: i + 1,
      meetingId: 1,
      status: 'APPROVED',
      version: 0,
      content: {
        question: '客户有固定供应商怎么谈',
        condition,
        answer: '分情况',
      },
    }),
  )
  const hits = rank('客户有固定供应', rows)
  assert.equal(hits.length, 2)
  assert.match(speech(hits), /配送[\s\S]*切换/)
  assert.equal(rank('客户怎么', rows).length, 0)
  assert.equal(rank('换合作方', [], rows).length, 0)
  assert.equal(rank('换合作方', rows, [rows[0]]).length, 2)
})
test('直读保留空格、正文时间和标点，允许缩短修订', () => {
  const first = '00:01 明天 10:30 面谈。\n00:04 这个报价不合适'
  const next = '00:04 报价合适\n00:08 再谈 A 品'
  const result = mergeTranscript(first, next)
  assert.equal(result, '00:01 明天 10:30 面谈。\n' + next)
  assert.equal(mergeTranscript(result, next), result)
})
test('首屏只显示当前问题的一段话术', () => {
  const rows = ['换供货商', '换供货商', '油价'].map((question, i) => ({
    meetingId: 1,
    version: 0,
    status: 'APPROVED',
    content: {
      question,
      script: '直接说',
      answer: '建议' + i,
      reasoning: '长篇分析',
    },
  }))
  const reply = quickReply(rows, '', '')
  assert.equal(reply.question, '换供货商')
  assert.equal(reply.answer, '直接说')
  assert.equal(
    quickReply([], '怎么做？\n先确认用量。', '').answer,
    '先确认用量。',
  )
})
