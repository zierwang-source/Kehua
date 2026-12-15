import request, { API_BASE_URL } from '../api/request'
import { Captions } from './captions'
import { meetings as api } from '../api/meeting'
import type { Answer, Display, Summary } from '../types/meeting'
import { mergeTranscript } from './meetingMatch'
import {
  answerOrigin,
  MeetingTurns,
  turnReply,
  type Turn,
} from './meetingTurns'
function desktop(cmd: string) {
  ;(window as any).chrome?.webview?.postMessage(cmd)
}
export class Session {
  theme: Record<string, string> = {}
  channel = 'ima'
  imaPrefix = ''
  imaSegment = ''
  priorIma = new Set<string>()
  switchSource(channel: string) {
    this.channel = channel
    if (channel === 'ima') {
      for (const line of this.imaSegment.split('\n')) this.priorIma.add(line)
      this.imaPrefix = this.raw
      this.imaSegment = ''
    }
    this.audioStart()
    this.source = '等待 ima 字幕'
    this.show()
  }
  audio = { mode: 'system', output: '', mic: '' }
  stream?: WebSocket
  cloudState = ''
  stopAudio() {
    const ws = this.stream
    this.stream = undefined
    if (ws?.readyState === 1) ws.send('{}')
    ws?.close()
  }
  audioStart() {
    this.stopAudio()
    if (!this.running || this.paused || this.channel !== 'qwen') return
    const chunks = new Captions(this.raw, this.started)
    const ws = (this.stream = new WebSocket(
      API_BASE_URL.replace(/^http/, 'ws') + '/voice',
    ))
    this.cloudState = '正在连接 Qwen'
    this.show()
    ws.onopen = () => {
      if (this.stream === ws) ws.send(JSON.stringify(this.audio))
    }
    ws.onmessage = (e) => {
      if (ws !== this.stream || this.paused) return
      const v = JSON.parse(e.data)
      this.cloudState = 'Qwen 转写中'
      if (v.type === 'caption') {
        const next = chunks.update(v)
        if (next !== this.raw) {
          this.latest = this.raw = next
          this.ask(false)
        }
      }
      this.show()
    }
    ws.onclose = () => {
      if (ws !== this.stream) return
      this.stream = undefined
      this.cloudState = '转写已断开。请检查设备、密钥或网络后重新连接'
      this.show()
    }
  }
  meeting?: Summary
  running = false
  paused = false
  raw = ''
  saved = ''
  source = '手动输入'
  rows: Answer[] = []
  turns = new MeetingTurns()
  private selected?: number
  get frames() {
    return this.turns.history.filter(
      (f) =>
        f.phase === 'local' ||
        f.phase === 'sent' ||
        (f.phase === 'waiting' && !!f.signal) ||
        !!f.error,
    )
  }
  get back() {
    const frames = this.frames
    const index = frames.findIndex((f) => f.id === this.selected)
    return index < 0 ? 0 : frames.length - 1 - index
  }
  select(id?: number) {
    const frames = this.frames
    this.selected =
      frames.some((f) => f.id === id) && frames[frames.length - 1]?.id !== id
        ? id
        : undefined
    this.show()
  }
  socket?: WebSocket
  requests = new Map<AbortController, Turn>()
  timer?: number
  refresh?: number
  started = 0
  lastDisplay = ''
  lastList = ''
  lastTranscript = ''
  reconnect?: number
  latest = ''
  saving?: Promise<void>
  notify = () => {}
  get transcript() {
    return this.raw
  }
  get current() {
    const f = this.frames[this.frames.length - 1 - this.back]
    const matches = f?.matches ?? []
    return { f, matches }
  }
  get display(): Display {
    const { f } = this.current
    const reply = turnReply(f)
    return {
      transcript: this.transcript,
      ...reply,
      status: [
        this.paused
          ? '已暂停'
          : this.channel === 'qwen'
            ? this.cloudState
            : this.source,
        this.back ? '历史' : '',
        f?.error,
      ]
        .filter(Boolean)
        .join(' · '),
      paused: this.paused,
    }
  }
  show() {
    this.notify()
    if (this.socket?.readyState !== 1) return
    const display = this.display
    const { f } = this.current
    const questions = this.frames
      .sort((a, b) => a.id - b.id)
      .map((t) => ({
        id: t.id,
        stamp: t.stamp,
        question: turnReply(t).question,
      }))
    const list = JSON.stringify(questions)
    const origin = answerOrigin(f)
    const header = {
      theme: this.theme,
      ...display,
      cloud: this.channel === 'qwen',
      transcript: undefined,
      origin,
      selected: f?.id,
      review: this.selected !== undefined && this.back > 0,
      newer: questions.filter((q) => q.id > (f?.id ?? 0)).length,
      retry: !!f?.error && !this.requests.size,
    }
    const key = JSON.stringify(header)
    if (
      key === this.lastDisplay &&
      list === this.lastList &&
      display.transcript === this.lastTranscript
    )
      return
    // ima can rewrite the last line. Send only the replaced suffix and reset on reconnect.
    let update: { offset: number; value: string } | undefined
    if (display.transcript !== this.lastTranscript) {
      let offset = Math.min(
        this.lastTranscript.lastIndexOf('\n') + 1,
        display.transcript.length,
      )
      if (!display.transcript.startsWith(this.lastTranscript.slice(0, offset)))
        offset = 0
      update = { offset, value: display.transcript.slice(offset) }
    }
    this.socket.send(
      JSON.stringify({
        ...header,
        update,
        questions: list === this.lastList ? undefined : questions,
      }),
    )
    this.lastDisplay = key
    this.lastList = list
    this.lastTranscript = display.transcript
  }
  async start() {
    this.meeting = (
      await api.create('实时会议 ' + new Date().toLocaleString())
    ).meeting
    this.started = Date.now()
    this.turns = new MeetingTurns(this.started)
    this.running = true
    this.connect()
    this.audioStart()
    this.show()
    let etag = ''
    const refresh = () =>
      fetch(API_BASE_URL + '/api/meetings/library', {
        headers: etag ? { 'If-None-Match': etag } : {},
      })
        .then(async (response) => {
          if (response.status === 304) return
          if (!response.ok) throw Error('读取失败')
          const r: Answer[] = await response.json()
          etag = response.headers.get('ETag') || ''
          if (
            r.length === this.rows.length &&
            r.every(
              (a, i) =>
                a.id === this.rows[i].id && a.version === this.rows[i].version,
            )
          )
            return
          this.turns.reconcile(r)
          if (!this.frames.some((f) => f.id === this.selected))
            this.selected = undefined
          this.rows = r
          this.show()
        })
        .catch(() => {
          // Keep the last confirmed snapshot during a transient local connection failure.
          this.source = '知识库读取失败'
          this.show()
        })
    void refresh()
    this.refresh = window.setInterval(() => {
      void refresh()
      void this.save()
    }, 3500)
    this.show()
  }
  async connect() {
    clearTimeout(this.reconnect)
    this.socket?.close()
    let url: string
    try {
      url = await request.post<string>('/api/overlay')
    } catch {
      this.source = '悬浮窗启动失败'
      this.show()
      return
    }
    if (!this.running) return
    this.socket?.close()
    const ws = (this.socket = new WebSocket(url))
    ws.onopen = () => {
      this.lastDisplay = ''
      this.lastList = ''
      this.lastTranscript = ''
      this.source = '等待 ima 字幕'
      this.show()
    }
    ws.onclose = () => {
      if (ws === this.socket && this.running) {
        desktop('restore')
        this.source = '悬浮窗未连接，可手动输入'
        this.reconnect = window.setTimeout(() => this.connect(), 3000)
        this.show()
      }
    }
    ws.onmessage = (e) => {
      if (!this.running || ws !== this.socket) return
      const { type, text } = JSON.parse(e.data)
      if (type === 'compact' || type === 'restore') desktop(type)
      if (type === 'stop') {
        void this.stop()
        return
      }
      if (type === 'pause') this.pause()
      if (type === 'select') return this.select(Number(text))
      if (type === 'latest') return this.select()
      if (type === 'retry') {
        const f = this.current.f
        if (
          !this.paused &&
          f?.id === Number(text) &&
          f.error &&
          !this.requests.size
        ) {
          f.error = ''
          f.generated = ''
          void this.answer(f, true)
        }
      }
      if (type === 'ask') this.ask(true)
      if (type === 'prev' || type === 'next')
        this.move(type === 'prev' ? 1 : -1)
      if (type === 'status') this.source = text
      if (
        this.channel === 'ima' &&
        (type === 'transcript' || type === 'snapshot') &&
        !this.paused
      ) {
        this.source = 'ima 原文直读'
        const fresh = text
          .split('\n')
          .filter((line: string) => !this.priorIma.has(line))
          .join('\n')
        this.imaSegment = mergeTranscript(this.imaSegment, fresh)
        const next = [this.imaPrefix, this.imaSegment]
          .filter(Boolean)
          .join('\n')
        if (next !== this.raw) {
          const historical = type === 'snapshot'
          const before = this.raw.split('\n')
          this.raw = next
          this.latest = this.raw
          if (!historical) {
            // A single refresh can finish one line and start another.
            const lines = next.split('\n')
            for (
              let i = Math.max(0, before.length - 1);
              i < lines.length;
              i++
            ) {
              if (lines[i] !== before[i])
                this.ask(false, [lines[i - 1] ?? '', lines[i]].join('\n'))
            }
          }
        }
      }
      this.show()
    }
  }
  save() {
    if (this.saving) return this.saving
    const text = this.transcript
    if (!this.meeting || text === this.saved) return Promise.resolve()
    const m = {
      ...this.meeting,
      duration: Math.round((Date.now() - this.started) / 1000),
    }
    this.saving = api
      .save(m, text)
      .then((d) => {
        this.meeting = d.meeting
        this.saved = text
      })
      .catch(() => {
        this.source = '保存失败，请复制原文'
        if (this.channel === 'qwen') this.cloudState = this.source
        this.show()
      })
      .finally(() => {
        this.saving = undefined
      })
    return this.saving
  }
  async stop() {
    desktop('restore')
    this.running = false
    this.stopAudio()
    clearInterval(this.refresh)
    clearTimeout(this.reconnect)
    this.cancel()
    this.socket?.close()
    await this.save()
    if (this.saved !== this.transcript) await this.save()
    this.show()
  }
  pause() {
    this.paused = !this.paused
    this.audioStart()
    if (this.paused) this.cancel()
    else {
      this.ask(false)
      this.schedule()
    }
    this.show()
  }
  move(n: number) {
    const index = Math.max(
      0,
      Math.min(this.frames.length - 1, this.frames.length - 1 - this.back - n),
    )
    this.select(
      index === this.frames.length - 1 ? undefined : this.frames[index]?.id,
    )
  }
  ask(force: boolean, source = this.latest || this.raw) {
    if (!this.running || this.paused) return
    const lines = source.trim().split('\n')

    const manual = this.turns.accept(
      lines[lines.length - 1],
      lines[lines.length - 2] ?? '',
      this.rows,
      Date.now(),
      force,
    )
    for (const [controller, frame] of this.requests) {
      if (!this.turns.history.includes(frame)) controller.abort()
    }
    if (manual) {
      this.selected = undefined
      void this.answer(manual, true)
    }
    this.schedule()
    this.show()
  }

  schedule() {
    clearTimeout(this.timer)
    if (!Number.isFinite(this.turns.next)) return
    this.timer = window.setTimeout(
      () => {
        if (this.paused) return
        const frame = this.turns.take(Date.now())
        if (frame) void this.answer(frame, false)
        this.schedule()
        this.show()
      },
      Math.max(0, this.turns.next - Date.now()),
    )
  }

  cancel() {
    clearTimeout(this.timer)
    this.turns.cancel()
    for (const controller of this.requests.keys()) controller.abort()
    this.requests.clear()
  }

  async answer(f: Turn, manual: boolean) {
    const controller = new AbortController()
    this.requests.set(controller, f)
    const { signal } = controller
    const timeout = window.setTimeout(() => {
      f.error = '回答超时，可手动重试'
      controller.abort()
      this.show()
    }, 20000)
    try {
      // Only uncertain matches need a paid semantic lookup. Keep local text visible.
      if (this.rows.length && !((manual || f.followUp) && f.matches.length)) {
        const lookup = new AbortController()
        signal.addEventListener('abort', () => lookup.abort(), { once: true })
        const deadline = window.setTimeout(() => lookup.abort(), 1600)
        try {
          const results = await api.search(
            f.followUp ? f.context : f.text.slice(-240),
            lookup.signal,
          )
          if (signal.aborted) return
          const hit = results.find((r) =>
            this.rows.some((a) => a.id === r.id && a.version === r.version),
          )
          if (
            !f.matches.length &&
            hit &&
            (!f.signal || f.signal.topic.test(hit.content.question ?? ''))
          ) {
            f.matches = [
              hit,
              ...this.rows.filter(
                (a) =>
                  a.id !== hit.id &&
                  a.content.question === hit.content.question,
              ),
            ]
            this.show()
          }
        } catch {
          if (!signal.aborted) f.error = '语义检索不可用'
        } finally {
          clearTimeout(deadline)
        }
      }
      if (signal.aborted) return
      const reference = f.matches
        .slice(0, 3)
        .map((a) =>
          [a.content.condition, a.content.answer || a.content.script]
            .filter(Boolean)
            .join('：'),
        )
        .join('\n')
        .slice(0, 420)
      const input =
        (reference ? '参考案例，仅在条件匹配时使用：' + reference + '\n' : '') +
        '根据最后的问题或新增条件回答。第一行概括问题，第二行用一段40到80字的口语直接回答，只给当前最合适的做法。\n' +
        f.context
      await api.live(input, signal, (token) => {
        if (!signal.aborted) {
          f.generated += token
          this.show()
        }
      })
      if (!signal.aborted && !f.generated.split('\n').slice(1).join('').trim())
        f.error = '未收到回答，可手动重试'
    } catch {
      if (!signal.aborted) f.error = '回答中断，可手动重试'
    } finally {
      clearTimeout(timeout)
      this.requests.delete(controller)
      this.show()
    }
  }
}
