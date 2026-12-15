export const API_BASE_URL =
  location.origin + location.pathname.replace(/\/$/, '')
async function send<T>(
  method: string,
  path: string,
  data?: unknown,
  signal?: AbortSignal,
): Promise<T> {
  const file = data instanceof File
  const r = await fetch(
    API_BASE_URL +
      path +
      (file ? '?name=' + encodeURIComponent(data.name) : ''),
    {
      method,
      signal,
      headers: file
        ? { 'Content-Type': 'application/octet-stream' }
        : { 'Content-Type': 'application/json' },
      body: file ? data : JSON.stringify(data),
    },
  )
  if (!r.ok) throw Error(await r.text())
  return r.json()
}
export default {
  get: <T>(p: string, opt?: { params: Record<string, string> }) =>
    send<T>('GET', p + (opt ? '?' + new URLSearchParams(opt.params) : '')),
  post: <T>(
    p: string,
    b?: unknown,
    opt?: { signal?: AbortSignal; timeout?: number },
  ) => send<T>('POST', p, b, opt?.signal),
  put: <T>(p: string, b: unknown) => send<T>('PUT', p, b),
  delete: (p: string) => send('DELETE', p),
  upload: <T>(p: string, b: FormData) => send<T>('POST', p, b.get('file')),
}
