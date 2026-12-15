import type { Answer } from '../types/meeting'
const clean = (s: string) => s.toLowerCase().replace(/[^\p{L}\p{N}]/gu, '')
const pairs = (s: string) =>
  new Set(Array.from(s.slice(1), (_, i) => s.slice(i, i + 2)))
const termsByRow = new WeakMap<Answer, Set<string>>()

export function utterance(line: string) {
  return line.replace(/^(?:\d+[:：])?\d+[:：]\d{2}\s+/, '').trim()
}

// Local hints can appear immediately. Paid calls need an actual question or obstacle.
export function needsAnswer(line: string) {
  const text = line.trim()
  if (clean(text).length < 5) return false
  const advice =
    /我们(的)?建议|我的建议|你可以|建议你|我觉得可以|我们先看一下|我给你讲|他会直接跟我讲/
  const request =
    /怎么(?!样)|如何|咋办|咋整|该不该|要不要.{0,8}(降|调|换|继续|放弃|跟|做)|有(没有|什么).{0,8}(办法|建议|思路|话术|策略)|帮我.{0,6}(想|分析|看看)|有什么招/
  if (request.test(text) && !advice.test(text)) return true
  if (
    /听得到|听得见|能听到|能看到|看得到|还有问题吗|还有什么问题|上线了吗|说完了吗|明白了吗/.test(
      text,
    )
  )
    return false
  if (advice.test(text)) return false
  if (
    /没动静|没消息|不想分|不想再找|不想多找|一直拖|谈不拢|不买单|没进展|卡住了|不搭理|不愿意换/.test(
      text,
    )
  )
    return true
  if (
    /[？?]$/.test(text) &&
    /应该|哪个|哪种|哪一个|是不是|还有没有|该怎么|哪几|做什么|问什么|先做|能帮|该.{1,8}吗/.test(
      text,
    )
  )
    return true
  const obstacle =
    /不愿|不肯|不想换|不考虑更换|嫌贵|太贵|拒绝率|被拒绝|没回|不回|没下文|没反应|不下单|被撬|被抢|卖不动|不知道.{0,6}(办|谈|说|做)|谈不下|太麻烦|太折腾|嫌.{0,12}麻烦|拿得少|进不去|推不动|不理我|压价|拖欠|不付款|不接受|不给见|没效果|没法|有点难/
  if (obstacle.test(text)) return true
  return (
    /[？?]$/.test(text) &&
    /为什么|能不能|值不值|可不可以|合不合适|行不行|有没有必要|选哪|该找|什么原因|什么方法|什么策略|怎样|咋|有啥|能给/.test(
      text,
    )
  )
}
export function sameQuestion(a: string, b: string) {
  const x = clean(a)
  const y = clean(b)
  if (!x || !y) return false
  if (x === y) return true
  if (Math.min(x.length, y.length) >= 6 && (x.startsWith(y) || y.startsWith(x)))
    return true
  const left = pairs(x)
  const right = pairs(y)
  let shared = 0
  for (const pair of left) if (right.has(pair)) shared++
  return shared >= 3 && shared / Math.max(left.size, right.size) >= 0.72
}
export function rank(text: string, rows: Answer[], semantic: Answer[] = []) {
  const q = pairs(clean(text.slice(-90)))
  const scores = rows
    .map((a) => {
      const c = a.content
      let terms = termsByRow.get(a)
      if (!terms) {
        terms = pairs(
          clean(
            [c.question, c.aliases, c.condition, c.context, c.original].join(
              ' ',
            ),
          ),
        )
        termsByRow.set(a, terms)
      }
      let hits = 0
      for (const t of q)
        if (
          terms.has(t) &&
          !['客户', '怎么', '我们', '这个', '一下', '现在'].includes(t)
        )
          hits++
      const pos = semantic.findIndex((b) => b.id === a.id)
      return {
        a,
        score:
          (hits >= 2 ? hits / Math.sqrt(terms.size || 1) : 0) +
          (pos < 0 ? 0 : 0.65 / (1 + pos)),
      }
    })
    .sort((a, b) => b.score - a.score)
  const topics = [
    ...new Set(
      scores.filter((x) => x.score > 0).map((x) => x.a.content.question),
    ),
  ].slice(0, 3)
  return topics.flatMap((k) =>
    scores.filter((x) => x.a.content.question === k).map((x) => x.a),
  )
}
// ima may shorten an unfinished line or roll older lines out of its window.
export function mergeTranscript(previous: string, snapshot: string) {
  const lines = new Map<string, string>()
  for (const line of (previous + '\n' + snapshot).split('\n')) {
    const stamp = line.match(/^((?:\d+[:：])?\d+[:：]\d{2})\s/)?.[1]
    if (stamp) lines.set(stamp.replace(/：/g, ':'), line)
  }
  return [...lines.values()].join('\n')
}

function brief(text: string, limit: number) {
  const s = text
    .replace(/\*\*|^#+\s*/g, '')
    .replace(/\s+/g, ' ')
    .trim()
  if (s.length <= limit) return s
  const head = s.slice(0, limit)
  const end = Math.max(
    head.lastIndexOf('。'),
    head.lastIndexOf('？'),
    head.lastIndexOf('！'),
  )
  return end >= 12 ? head.slice(0, end + 1) : head + '…'
}

export function quickReply(
  matches: Answer[],
  generated: string,
  original: string,
) {
  const [question, ...body] = generated.trimStart().split('\n')
  const first = matches[0]?.content
  const advice = brief(body.join(' '), 80)
  const local = brief(first?.script || first?.answer || '', 80)
  return {
    question: brief(
      (body.length && question) || first?.question || original,
      38,
    ),
    answer: advice || local,
  }
}

export function speech(rows: Answer[]) {
  return rows
    .map(({ content: c, meetingId }) =>
      [
        c.script || c.answer,
        c.condition && '适用 · ' + c.condition,
        c.reasoning && '思路 · ' + c.reasoning,
        c.action && '下一步 · ' + c.action,
        c.exclusion && '不适用 · ' + c.exclusion,
        ['已审案例', c.speaker, '会议 ' + meetingId]
          .filter(Boolean)
          .join(' · '),
      ]
        .filter(Boolean)
        .join('\n'),
    )
    .join('\n\n')
}
