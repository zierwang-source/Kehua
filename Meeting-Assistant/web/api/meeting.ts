import request, { API_BASE_URL } from './request'
import type { Answer, Category, Detail, Summary } from '../types/meeting'
const base = '/api/meetings'
const form = (file: File) => {
  const data = new FormData()
  data.append('file', file)
  return data
}
export const meetings = {
  list: (q = '') => request.get<Summary[]>(base, { params: { q } }),
  read: (id: number) => request.get<Detail>(base + '/' + id),
  create: (title: string, transcript = '') =>
    request.post<Detail>(base, { title, transcript, duration: 0, version: 0 }),
  save: (m: Summary, transcript: string) =>
    request.put<Detail>(base + '/' + m.id, { ...m, transcript }),
  remove: (id: number) => request.delete(base + '/' + id),
  parse: (file: File) => request.upload<string>(base + '/parse', form(file)),
  audio: (id: number, file: File) =>
    request.upload<Detail>(base + '/' + id + '/audio', form(file)),
  url: (id: number, path: string) =>
    API_BASE_URL + base + '/' + id + '/' + path,
  extract: (id: number) => request.post(base + '/' + id + '/extract'),
  change: (id: number, changes: Answer[]) =>
    request.put<Detail>(base + '/' + id + '/answers', { changes }),
  library: () => request.get<Answer[]>(base + '/library'),
  categories: () =>
    request.post<{ items: Category[] }>(
      base + '/categories',
      {},
      { timeout: 300000 },
    ),
  search: (text: string, signal?: AbortSignal) =>
    request.post<Answer[]>(base + '/search', { text }, { signal }),
  async live(text: string, signal: AbortSignal, token: (s: string) => void) {
    const r = await fetch(API_BASE_URL + base + '/live', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'text/event-stream',
      },
      body: JSON.stringify({ text }),
      signal,
    })
    if (!r.body || !r.ok) throw Error('DeepSeek 连接失败')
    const reader = r.body.pipeThrough(new TextDecoderStream()).getReader()
    let buffer = ''
    for (;;) {
      const part = await reader.read()
      if (part.done) throw Error('DeepSeek 输出中断')
      const lines = (buffer + part.value).split('\n')
      buffer = lines.pop()!
      for (const line of lines) {
        if (!line.startsWith('data:')) continue
        const data = JSON.parse(line.slice(5))
        if (data.error) throw Error('请检查 DeepSeek 配置')
        if (data.done) return
        token(data.token)
      }
    }
  },
}
