import { test } from 'node:test'
import assert from 'node:assert/strict'
import { MeetingTurns, limits } from './meetingTurns.ts'
import type { Answer } from '../types/meeting'

// Opt in to a local record. This test never sends transcript text to either provider.
test(
  '按原始时间戳回放本机会议，比较不同字幕更新粒度',
  { skip: !process.env.MEETING_REPLAY_ID },
  async () => {
    const base = process.env.MEETING_TEST_URL! + 'api/meetings'
    const id = Number(process.env.MEETING_REPLAY_ID)
    const rows: Answer[] = await (await fetch(base + '/library')).json()
    const source: string = (await (await fetch(base + '/' + id)).json())
      .transcript
    const blocks = [...source.matchAll(/^(\d{1,3}:\d\d)\s*\n([^\n]+)/gm)].map(
      (m) => ({
        stamp: m[1],
        text: m[2],
        ms: m[1].split(':').reduce((n, v) => 60 * n + Number(v), 0) * 1000,
      }),
    )
    assert.ok(blocks.length > 1)
    for (const step of [2, 5, 12]) {
      const t = new MeetingTurns()
      const timing: number[] = []
      let prev = ''
      const drain = (until: number) => {
        while (Number.isFinite(t.next) && t.next <= until) t.take(t.next)
      }
      blocks.forEach(({ stamp, text, ms }, i) => {
        const span = Math.max(0, (blocks[i + 1]?.ms ?? ms + 19000) - ms - 500)
        for (let n = step; n < text.length + step; n += step) {
          const now = ms + Math.floor(Math.min(1, n / text.length) * span)
          drain(now)
          const start = performance.now()
          t.accept(stamp + ' ' + text.slice(0, n), prev, rows, now)
          timing.push(performance.now() - start)
        }
        prev = stamp + ' ' + text
      })
      drain(Infinity)
      const local = new Set(
        t.history
          .filter((f) => f.phase === 'local')
          .map((f) => f.matches[0]?.content.question),
      )
      console.log({
        step,
        events: timing.length,
        rounds: t.requests.length,
        localTopics: local.size,
        limited: t.history.filter((f) => f.phase === 'limited').length,
        p95ms: timing.sort((a, b) => a - b)[Math.floor(timing.length * 0.95)],
      })
      assert.ok(t.requests.length <= limits.perMeeting)
      assert.ok(
        t.requests.every(
          (time) =>
            t.requests.filter((n) => n <= time && n > time - 60000).length <=
            limits.perMinute,
        ),
      )
    }
  },
)
