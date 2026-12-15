import type { Answer } from '../types/meeting'
import { resolveSignal, salesSignal, type SalesSignal } from './salesSignals.ts'
import {
  needsAnswer,
  quickReply,
  rank,
  sameQuestion,
  utterance,
} from './meetingMatch.ts'

export type Turn = {
  signal?: SalesSignal
  followUp?: boolean
  anchor?: string
  text: string
  context: string
  segment: string
  caption?: string
  matches: Answer[]
  generated: string
  error: string
  id: number
  stamp: string
  title?: string
  phase: 'preview' | 'waiting' | 'local' | 'sent' | 'limited'
  due: number
}

// These limits count automatic dispatches, including cancelled or failed ones.
export const limits = {
  perMinute: 4,
  perMeeting: 40,
  quietMs: 850,
  gapMs: 2500,
}
export function turnReply(f?: Turn) {
  const reply = quickReply(
    f?.followUp ? [] : (f?.matches ?? []),
    f?.generated ?? '',
    f?.text ?? '',
  )
  if (f?.title && !f.generated.includes('\n'))
    reply.question = f.title.length > 40 ? f.title.slice(0, 39) + '…' : f.title
  return reply
}

export function answerOrigin(f?: Turn) {
  if (!turnReply(f).answer) return ''
  return f?.matches.length ? '知识库命中' : 'AI 回答'
}

const questionBreak = /(?<=[？?])\s*(?=\S)/
const normalize = (s: string) =>
  s
    .toLowerCase()
    .replace(/[^\p{L}\p{N}]/gu, '')
    .replace(
      /特别在意价格|只看价钱|只看价格|价格敏感|在乎价格|在意价格/g,
      '看重价格',
    )
    .replace(/搞活动|做活动/g, '促销')
    .replace(/试试看|试一下|试一试/g, '试用')
    .replace(/老供货商|固定供货商/g, '固定供应商')
const filler = new Set([
  '客户',
  '怎么',
  '如何',
  '我们',
  '这个',
  '老板',
  '现在',
  '一下',
  '办呢',
  '么办',
  '问题',
  '产品',
])
function terms(s: string) {
  const t = normalize(s)
  return new Set(
    Array.from(t.slice(1), (_, i) => t.slice(i, i + 2)).filter(
      (x) => !filler.has(x),
    ),
  )
}
function overlap(a: Set<string>, b: Set<string>) {
  let n = 0
  for (const x of a) if (b.has(x)) n++
  return n
}
const evidence = new WeakMap<
  Answer,
  { topic: Set<string>; condition: Set<string> }
>()
function words(row: Answer) {
  let value = evidence.get(row)
  if (!value) {
    const c = row.content
    value = {
      topic: terms([c.question, c.aliases].join(' ')),
      condition: terms([c.condition, c.aliases].join(' ')),
    }
    evidence.set(row, value)
  }
  return value
}
function conditionMatch(text: string, rows: Answer[]) {
  const q = terms(text)
  const scores = rows
    .map((row) => ({ row, n: overlap(q, words(row).condition) }))
    .sort((a, b) => b.n - a.n)
  return scores[0]?.n >= 2 && scores[0].n > (scores[1]?.n ?? 0)
    ? scores[0].row
    : undefined
}
const shift =
  /如果|假如|要是|但是|可是|换成|反过来|其实是|不是.{0,14}是|那他|那要|只看|特别看重|另一种|还有一种|不考虑|不接受|不愿意试|没有促销|预算|账期/
const follow =
  /^(那|如果|假如|要是|但是|可是|换成|反过来|其实|对方|他|这种|还有|为什么|具体|再|能不能)/
const unfinished =
  /(如果|假如|因为|但是|然后|比如|就是说|要是|我想问|还有一个问题|怎么|如何)[，,、…]*$/
const newConstraint =
  /不愿意试|不接受|没有促销|不是.{0,14}是|不考虑|预算|账期|赊账|不让|不能|不肯试|不愿试|不同意|只能|不降价|没活动/

export class MeetingTurns {
  history: Turn[] = []
  private sequence = 0
  private started: number
  constructor(started = 0) {
    this.started = started
  }
  private identity(raw: string, now: number) {
    const stamp = raw.match(/^(\d+(?:[:：]\d\d){1,2})\s/)?.[1]
    const seconds = stamp
      ? stamp.split(/[:：]/).reduce((n, v) => 60 * n + Number(v), 0)
      : Math.max(0, Math.floor((now - this.started) / 1000))
    return {
      caption: utterance(raw),
      id: ++this.sequence,
      stamp: [
        Math.floor(seconds / 3600),
        Math.floor(seconds / 60) % 60,
        seconds % 60,
      ]
        .map((n) => String(n).padStart(2, '0'))
        .join(':'),
    }
  }
  requests: number[] = []
  private pending = new Set<Turn>()
  private lastManual = -Infinity

  // Replace the caption's previous prediction, keeping the clickable ID.
  // The session cancels streams attached to the displaced object.
  private publish(next: Turn) {
    const last = this.history[this.history.length - 1]
    const previous = next.segment
      ? this.history.find((t) => t.segment === next.segment)
      : last?.caption &&
          next.caption?.startsWith(last.caption) &&
          next.caption.split(questionBreak).length ===
            last.caption.split(questionBreak).length
        ? last
        : undefined
    if (previous) {
      this.pending.delete(previous)
      this.history.splice(this.history.indexOf(previous), 1)
      next.id = previous.id
      next.stamp = previous.stamp
    }
    this.history.push(next)
  }

  private conditionTurn(
    old: Turn,
    raw: string,
    now: number,
    segment: string,
    title: string,
    matches: Answer[],
    signal = old.signal,
  ) {
    this.publish({
      ...this.identity(raw, now),
      signal,
      text: signal?.query ?? old.text,
      title,
      segment,
      context: [old.text, title].join('\n'),
      matches,
      generated: '',
      error: '',
      phase: 'local',
      due: 0,
    })
  }

  cancel() {
    for (const f of this.pending) f.phase = 'preview'
    this.pending.clear()
  }

  // A changed or revoked case must not survive in a cached answer.
  reconcile(rows: Answer[]) {
    const versions = new Map(rows.map((a) => [a.id, a.version]))
    this.history = this.history.filter((f) => {
      const valid = f.matches.every((a) => versions.get(a.id) === a.version)
      if (!valid) this.pending.delete(f)
      return valid
    })
  }

  accept(
    raw: string,
    previous: string,
    rows: Answer[],
    now: number,
    manual = false,
  ) {
    const line = utterance(raw)
    if (!line) return
    const parts = line.split(questionBreak)
    const stamp = raw.slice(0, raw.length - line.length).trim()
    // ima can deliver two finished questions in one update.
    if (!manual && parts.length > 1 && stamp) {
      const first = parts.slice(0, -1).join(' ')
      const preceding = stamp + '/' + (parts.length - 1)
      if (!this.history.some((t) => t.segment === preceding))
        this.accept(stamp + ' ' + first, previous, rows, now)
    }
    const segment = stamp ? stamp + '/' + parts.length : ''
    const tail = parts[parts.length - 1]
    const old = this.history[this.history.length - 1]
    const prior =
      parts.length > 1 ? parts[parts.length - 2] : utterance(previous)
    const short =
      /^(那|所以|这个|接下来)?(怎么|咋|如何|该怎么)/.test(tail) &&
      tail.length < 12
    const focus = short && prior ? prior + ' ' + tail : tail
    // Invitations to speak and requests for an actual count need a participant,
    // not a guessed recommendation from the nearest historical case.
    const handoff =
      /(?:你这边|大家|各位|还有谁|其他人).{0,8}(?:有没有|还有|有什么).{0,4}(?:建议|补充|要说|意见)/
    const factCheck =
      /多少(?:个|家|种|款|位|人|件|箱|吨|公斤|块|元).{0,10}(?:呢|吗|[？?])/
    const vagueObstacle =
      /拒绝率/.test(tail) &&
      !/怎么|如何|原因是|不愿|不想|嫌|太贵|供应|合作|[？?]/.test(tail)
    if (
      !manual &&
      (vagueObstacle ||
        ((handoff.test(tail) || factCheck.test(tail)) &&
          !/怎么|如何|应该|合适|建议订|才够/.test(tail)))
    ) {
      if (old?.phase === 'waiting' && old.segment === segment) {
        this.pending.delete(old)
        old.phase = 'preview'
      }
      return
    }
    const guidance =
      /我们(的)?建议|我建议|你可以先|我觉得你|你要怎么讲|你接下来就是|我给你讲|建议你|我觉得这个可以|我们大概的.{0,3}思路/
    const reporting =
      /整体来看|整体来讲|我们.{0,10}(销售|业绩).{0,15}(下降|下滑|提升)|周度|活跃客户数.{0,8}(下降|下滑|减少)|我们下半月|这个是整体|我们来.{0,5}反馈|月度.{0,8}反馈|下周.{0,8}月会/
    if (
      !manual &&
      (guidance.test(tail) ||
        (reporting.test(tail) && !/怎么办|怎么解决|如何处理/.test(tail)))
    ) {
      if (old?.phase === 'waiting' && old.segment === segment) {
        this.pending.delete(old)
        old.phase = 'preview'
      }
      return
    }
    const signal = salesSignal(tail, parts.length > 1 ? '' : previous)
    if (!manual && signal) {
      const hits = resolveSignal(signal, rows)
      const existing = this.history
        .slice()
        .reverse()
        .find(
          (f) =>
            f.signal?.query === signal.query ||
            (hits.length &&
              f.matches[0]?.content.question === hits[0].content.question),
        )
      if (existing) {
        if (
          old !== existing &&
          old?.phase === 'waiting' &&
          old.segment === segment
        ) {
          this.pending.delete(old)
          old.phase = 'preview'
        }
        if (
          hits.length &&
          (!existing.signal ||
            signal.clarify ||
            !existing.matches.length ||
            (existing.signal &&
              existing.signal.condition?.source !== signal.condition?.source))
        ) {
          if (
            existing.matches.length &&
            existing.matches[0].id !== hits[0].id
          ) {
            const title =
              signal.query !== existing.signal?.query ? signal.query : tail
            this.conditionTurn(existing, raw, now, segment, title, hits, signal)
            return
          }
          existing.matches = hits
        }
        existing.text = signal.query
        existing.signal = signal
        if (existing !== old) {
          this.history.splice(this.history.indexOf(existing), 1)
          this.history.push(existing)
        }
        return
      }
      if (old?.phase === 'waiting' && old.segment === segment) {
        this.pending.delete(old)
        old.phase = 'preview'
      }
      const frame: Turn = {
        signal,
        text: signal.query,
        segment,
        context: [prior, tail, signal.query].join('\n').slice(-300),
        matches: hits,
        generated: '',
        error: '',
        ...this.identity(raw, now),
        phase: hits.length ? 'local' : 'waiting',
        due: now + 350,
      }
      this.publish(frame)
      if (!hits.length) this.pending.add(frame)
      return
    }
    if (
      !manual &&
      old &&
      old.phase !== 'preview' &&
      normalize(old.text) === normalize(focus)
    )
      return
    const q = terms(focus)
    const ranked = rank(normalize(focus), rows)
    const topic = ranked[0]?.content.question
    // Without a scenario clue, keep the original review order. A shorter
    // condition description should not make that scenario the default.
    let matches = ranked
      .filter((a) => a.content.question === topic)
      .sort((a, b) => (a.id ?? 0) - (b.id ?? 0))
    const normalized = normalize(focus)
    const strong = matches.some((a) => {
      const hits = overlap(q, words(a).topic)
      if (hits < 3) return false
      const title = normalize(a.content.question ?? '')
      if (
        /哪个|优先|先做哪/.test(tail) &&
        !/哪个|优先|分配|怎么分|先做/.test(title)
      )
        return false
      if (hits >= 5) return true
      // Scattered pairs such as “开发” and “新店” alone are ambiguous.
      return [
        title,
        ...(a.content.aliases ?? '').split(/\s+/).map(normalize),
      ].some((term) => {
        for (let i = 0; i + 4 <= term.length; i++)
          if (normalized.includes(term.slice(i, i + 4))) return true
        return false
      })
    })
    const intent = needsAnswer(focus)
    const priorCases = old?.matches ?? []
    const changed =
      shift.test(tail) || follow.test(tail) || newConstraint.test(tail)
    const related =
      !!old && (!strong || topic === priorCases[0]?.content.question)
    const followUp =
      related &&
      changed &&
      !/我们(的)?建议|建议你|你可以/.test(tail) &&
      (intent ||
        (tail.length < 36 && /呢[。！？?]?$/.test(tail)) ||
        (newConstraint.test(tail) &&
          /如果|要是|假如|要求|怎么办|不接受|不愿试/.test(tail)))
    if (
      !manual &&
      (!normalize(tail) ||
        (!intent && !followUp && (!strong || tail.length > 35)))
    ) {
      if (old?.phase === 'waiting' && old.segment === segment) {
        this.pending.delete(old)
        old.phase = 'preview'
      }
      return
    }
    // A stronger local match can replace a pending AI answer without another request.
    if (
      !manual &&
      !strong &&
      segment &&
      this.history.some(
        (f) =>
          f.segment === segment &&
          (f.phase === 'sent' || f.phase === 'limited'),
      )
    )
      return
    const correction = tail.match(/不是.+?(?:而是|是)(.+)/)?.[1]
    const branch =
      related &&
      priorCases.length > 1 &&
      (correction || !newConstraint.test(tail))
        ? conditionMatch(correction || tail, priorCases)
        : undefined
    if (!manual && branch && old && (followUp || strong || intent)) {
      if (branch.id !== priorCases[0]?.id) {
        this.conditionTurn(old, raw, now, segment, tail, [
          branch,
          ...priorCases.filter((a) => a !== branch),
        ])
      }
      return
    }
    const different =
      followUp &&
      !sameQuestion(old.text, focus) &&
      (newConstraint.test(tail) ||
        /如果|假如|要是|换成|反过来|具体|为什么|还有一种/.test(tail))
    if (!manual) {
      const cached = this.history
        .slice()
        .reverse()
        .find((f) => {
          if (f.phase === 'preview' || f.phase === 'waiting') return false
          if (different)
            return (
              normalize(f.text) === normalize(focus) && f.anchor === old.anchor
            )
          if (
            strong &&
            f.matches.length &&
            topic !== f.matches[0].content.question
          )
            return false
          return (
            ((strong || (topic && f === old && !changed)) &&
              topic === f.matches[0]?.content.question) ||
            sameQuestion(f.text, focus) ||
            (!!segment && f.segment === segment && !strong)
          )
        })
      if (cached) {
        if (cached !== old && intent) {
          this.history.splice(this.history.indexOf(cached), 1)
          this.history.push(cached)
        }
        return
      }
    } else {
      if (now - this.lastManual < 1000) return
      this.lastManual = now
    }
    if (!strong) matches = []
    if ((different || manual) && related && priorCases.length)
      matches = priorCases
    const selected = conditionMatch(focus, matches)
    if (selected) matches = [selected, ...matches.filter((a) => a !== selected)]
    const reuse =
      old &&
      !manual &&
      (old.phase === 'preview' || old.phase === 'waiting') &&
      ((!!segment && segment === old.segment) ||
        sameQuestion(old.text, focus) ||
        (!!topic && topic === old.matches[0]?.content.question))
    const f: Turn = reuse
      ? old
      : {
          text: '',
          context: '',
          segment: '',
          matches: [],
          generated: '',
          error: '',
          ...this.identity(raw, now),
          phase: 'preview',
          due: 0,
        }
    if (!reuse) this.publish(f)
    this.pending.delete(f)
    f.text = focus
    const continuing = reuse && f.followUp
    f.followUp = continuing || different || (manual && matches.length > 0)
    if (continuing && !matches.length) matches = f.matches
    f.anchor = f.followUp
      ? f.anchor ||
        matches[0]?.content.script ||
        matches[0]?.content.answer ||
        old?.generated.split('\n')[1]
      : undefined
    f.segment = segment
    f.matches = matches
    f.context = [
      continuing
        ? f.context.split('\n')[0]
        : different || manual
          ? old?.text
          : '',
      prior,
      tail,
    ]
      .filter(Boolean)
      .filter((s, i, a) => a.indexOf(s) === i)
      .join('\n')
      .slice(-300)
    if (manual) {
      this.cancel()
      f.phase = 'sent'
      return f
    }
    if (strong && !different) {
      f.phase = 'local'
      return
    }
    if ((!intent && !different) || unfinished.test(tail)) {
      f.phase = 'preview'
      return
    }
    f.phase = 'waiting'
    f.due = now + (/[？?]|怎么|如何|咋办/.test(tail) ? limits.quietMs : 2500)
    this.pending.add(f)
  }

  get next() {
    return Math.min(...Array.from(this.pending, (f) => f.due))
  }
  take(now: number) {
    const f = [...this.pending].find((t) => t.due <= now)
    if (!f) return
    const last = this.requests[this.requests.length - 1] ?? -Infinity
    if (now - last < limits.gapMs) {
      f.due = last + limits.gapMs
      return
    }
    this.pending.delete(f)
    if (
      this.requests.length >= limits.perMeeting ||
      this.requests.filter((t) => now - t < 60000).length >= limits.perMinute
    ) {
      f.phase = 'limited'
      f.error = '已达自动调用上限，可手动回答'
      return
    }
    this.requests.push(now)
    f.phase = 'sent'
    return f
  }
}
