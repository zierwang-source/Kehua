import assert from 'node:assert/strict'
import test from 'node:test'
import { performance } from 'node:perf_hooks'
import { answerOrigin, MeetingTurns, limits } from './meetingTurns.ts'
import type { Answer } from '../types/meeting'

const rows: Answer[] = [
  '客户习惯一家配齐',
  '客户看重价格，促销时价差拉大',
  '客户愿意试新品',
].map((condition, i) => ({
  id: i + 1,
  version: 0,
  meetingId: 1,
  status: 'APPROVED',
  content: {
    question: '客户有固定供应商怎么切入',
    condition,
    answer: ['保持联系', '活动时再报价', '送小样'][i],
  },
}))
function drain(t: MeetingTurns, now: number) {
  const sent = []
  while (t.next <= now) {
    const f = t.take(now)
    if (f) sent.push(f)
  }
  return sent
}
test('半句先命中，补全后换案例仍沿用原问题编号', () => {
  const other = {
    ...rows[0],
    id: 9,
    content: { question: '门店库存积压怎么处理', answer: '先核对库存' },
  }
  for (const stamp of ['00:01 ', '']) {
    const t = new MeetingTurns()
    const library = [...rows, other]
    t.accept(stamp + '门店库存积压', '', library, 0)
    const id = t.history[0].id
    t.accept(
      stamp + '门店库存积压，客户有固定供应商怎么切入？',
      '',
      library,
      200,
    )
    assert.equal(t.history.length, 1)
    assert.equal(t.history[0].id, id)
    assert.equal(t.history[0].matches[0].id, 1)
    assert.equal(t.next, Infinity)
  }
})
test('同一时间戳的独立问题保留，AI整理案例后仍显示命中', () => {
  const t = new MeetingTurns()
  t.accept('00:01 客户有固定供应商怎么切入？', '', rows, 0)
  const first = t.history[0]
  assert.equal(answerOrigin(first), '知识库命中')
  first.generated = '问题\n根据案例整理的回答'
  assert.equal(answerOrigin(first), '知识库命中')
  t.accept('00:01 客户有固定供应商怎么切入？员工提成如何计算？', '', rows, 100)
  assert.equal(t.history.length, 2)
  const second = t.history[1]
  assert.equal(answerOrigin(second), '')
  second.generated = '提成\n根据毛利计算'
  assert.equal(answerOrigin(second), 'AI 回答')
})
test('本地先答并锁定，价格追问保留原答案，未知账期条件只调一次', () => {
  const t = new MeetingTurns()
  t.accept('00:01 客户有固定供应商', '', rows, 0)
  assert.equal(t.history[0].phase, 'local')
  t.accept('00:02 那如果这个客户特别在意价格呢？', '', rows, 1000)
  assert.equal(t.history.length, 2)
  assert.equal(t.history[0].matches[0].content.answer, '保持联系')
  assert.equal(t.history[1].matches[0].content.answer, '活动时再报价')
  t.accept('00:03 那如果他要求三个月账期怎么办？', '', rows, 2000)
  t.accept('00:03 那如果他要求三个月账期怎么办？', '', rows, 2300)
  assert.equal(drain(t, 4000).length, 1)
  assert.match(t.history[t.history.length - 1].context, /固定供应商/)
  t.accept('00:04 那如果他要求三个月账期怎么办？', '', rows, 6000)
  assert.equal(drain(t, 9000).length, 0)
})
test('闲聊、半句、同句修订、撤回和手动连按', () => {
  const t = new MeetingTurns()
  for (const s of ['大家能听得到吗？', '今天先谈销售', '如果客户问我怎么'])
    t.accept(s, '', [], 0)
  assert.equal(drain(t, 5000).length, 0)
  t.accept('00:01 门店要做团购怎么谈？', '', [], 6000)
  t.accept('00:01 门店要做团购如何报价？', '', [], 6400)
  assert.equal(drain(t, 7000).length, 0)
  assert.equal(drain(t, 7600).length, 1)
  t.accept('00:02 门店要做团购如何报价', '', [], 9000)
  assert.equal(drain(t, 11000).length, 0)
  assert.ok(t.accept('手动回答', '', [], 12000, true))
  assert.equal(t.accept('手动回答', '', [], 12001, true), undefined)
  t.accept('客户有固定供应商', '', rows, 13000)
  t.reconcile([])
  assert.ok(t.history.every((f) => !f.matches.length))
})
test('两小时虚拟会议，反复改写、换时间戳、重放同一问题', () => {
  const t = new MeetingTurns(),
    times: number[] = []
  const samples = [
    '客户有固定供应商',
    '客户有固定供应商，怎么切入？',
    '大家能听到吗？',
    '门店装修期间怎么维持客流？',
    '门店装修期间，怎么维持客流',
    '好的，谢谢',
  ]
  for (let i = 0; i < 24000; i++) {
    const now = i * 300
    const stamp =
      Math.floor(i / 200) +
      ':' +
      String(Math.floor(i / 4) % 60).padStart(2, '0')
    const start = performance.now()
    t.accept(
      stamp + ' ' + samples[Math.floor(i / 8) % samples.length],
      '',
      rows,
      now,
    )
    drain(t, now)
    times.push(performance.now() - start)
  }
  times.sort((a, b) => a - b)
  console.log(
    '24000 events, local p95 ms',
    times[22800].toFixed(3),
    'dispatches',
    t.requests.length,
    'history',
    t.history.length,
  )
  assert.equal(t.requests.length, 1)
})
test('密集新问题触发分钟和整场上限，手动仍可用', () => {
  const t = new MeetingTurns()
  for (let i = 0; i < 180; i++) {
    const s = Array.from({ length: 10 }, (_, j) =>
      String.fromCharCode(0x4e00 + i * 10 + j),
    ).join('')
    t.accept(s + '如何处理？', '', [], i * 4000)
    drain(t, i * 4000 + 1000)
  }
  assert.equal(t.requests.length, limits.perMeeting)
  for (const at of t.requests)
    assert.ok(
      t.requests.filter((n) => n <= at && n > at - 60000).length <=
        limits.perMinute,
    )
  assert.ok(t.accept('仍需手动回答', '', [], 800000, true))
})
test('不同问题排队，不因下一句话覆盖，暂停取消待发送请求', () => {
  const t = new MeetingTurns()
  t.accept('00:01 门店怎么安排夜班？', '', [], 0)
  t.accept('00:02 外卖平台如何结算？', '', [], 250)
  assert.equal(drain(t, 1500).length, 1)
  assert.equal(drain(t, 4500).length, 1)
  t.accept('怎么给员工算提成？', '', [], 5000)
  t.cancel()
  assert.equal(drain(t, 8000).length, 0)
})
test('自然口语困境会进入检索，讲解、设备确认和业绩汇报保持安静', () => {
  for (const q of [
    '这家一直没动静',
    '他嫌分开买太折腾',
    '第一次拜访应该问些什么？',
    '门店订货少了，是不是换人了？',
  ]) {
    const t = new MeetingTurns()
    t.accept(q, '', [], 0)
    assert.equal(drain(t, 3000).length, 1, q)
  }
  const t = new MeetingTurns()
  for (const s of [
    '我们这个月整体销量有些下滑',
    '你能听到吗？',
    '我建议你可以先加微信',
    '我们来看看大家最近怎么样',
    '还有其他问题吗？',
  ])
    t.accept(s, '', [], 0)
  assert.equal(drain(t, 5000).length, 0)
})
test('同时间戳的两个完整问题独立处理，撤回未发出的误识别', () => {
  const t = new MeetingTurns()
  t.accept('01:00 门店客流怎么提升？', '', [], 0)
  drain(t, 1000)
  t.accept('01:00 门店客流怎么提升？员工提成如何计算？', '', [], 2000)
  assert.equal(drain(t, 4500).length, 1)
  t.accept('01:02 门店账单怎么处理？', '', [], 5000)
  t.accept('01:02 门店账单已经处理好了。', '', [], 5200)
  assert.equal(drain(t, 9000).length, 0)
})
test('换一种说法也识别线上比价、报价停滞和采购量变化', () => {
  const cases: Answer[] = [
    ['客户说网上更便宜，怎么谈？', '非标品', '带样比较'],
    ['报价单发了不下单怎么办', '报价后沉默', '只列重点品'],
    ['老客户进货量下降怎么办', '有转单迹象', '先查去向'],
    ['老客户进货量下降怎么办', '门店自身用量变少', '按消耗补货'],
  ].map(([question, condition, answer], i) => ({
    id: 101 + i,
    meetingId: 2,
    version: 0,
    status: 'APPROVED',
    content: { question, condition, answer },
  }))
  const t = new MeetingTurns()
  const show = (s: string) => {
    t.accept(s, '', cases, 0)
    return t.history[t.history.length - 1]?.matches[0]?.content.answer
  }
  assert.equal(show('人家拿电商的价跟我对比'), '带样比较')
  assert.equal(show('价目表寄过去好几天，还是没动静'), '只列重点品')
  assert.equal(show('最近这家采购量下降了'), '先查去向')
  assert.equal(show('采购量下降是因为客流减少'), '按消耗补货')
  assert.equal(t.next, Infinity)
})
test('点名征求意见、询问实际数量和汇报不触发；真正的订货建议放行', () => {
  const t = new MeetingTurns()
  for (const text of [
    '各位还有什么意见？',
    '你这边有没有什么建议？',
    '里面有多少款商品呢？',
    '本月活跃客户数下滑了',
    '最近拒绝率比较高',
  ])
    t.accept(text, '', [], 0)
  assert.equal(t.history.length, 0)
  t.accept('新店第一次应该订多少箱才合适？', '', [], 1000)
  assert.equal(drain(t, 5000).length, 1)
})
test('没有已审核的对应案例，不能拿不相关的案例代替', () => {
  const t = new MeetingTurns()
  t.accept('既想省钱又不能降低品质，有没有办法？', '', rows, 0)
  const [f] = drain(t, 3000)
  assert.equal(f.matches.length, 0)
  assert.match(f.context, /品质/)
})
