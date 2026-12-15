import { Foot, palette } from './Home'
import req from '../api/request'
import Source from './Source'
import { useEffect, useRef, useState } from 'react'
import { Session } from '../utils/meetingSession'
export default function LiveMeeting() {
  const ref = useRef(new Session()),
    s = ref.current
  const [, render] = useState(0),
    [busy, setBusy] = useState(false)
  s.notify = () => render((v) => v + 1)
  useEffect(() => {
    const w = window as Window & {
      finishMeeting?: () => void
      finishing?: boolean
      saveFailed?: boolean
    }
    w.finishMeeting = async () => {
      const current = ref.current
      w.finishing = true
      try {
        if (current.meeting) await current.stop()
        w.saveFailed = !!current.meeting && current.saved !== current.transcript
      } finally {
        w.finishing = false
      }
    }
    const warn = (e: BeforeUnloadEvent) => {
      if (s.running) e.preventDefault()
    }
    window.addEventListener('beforeunload', warn)
    return () => {
      window.removeEventListener('beforeunload', warn)
      if (s.running) void s.stop()
    }
  }, [s])
  const [id, I] = useState(4),
    [preview, V] = useState(4)
  const choose = (i: number, save = false) => {
    V(i)
    s.theme = palette(i)
    s.show()
    if (save) {
      I(i)
      req.post('/api/theme', { id: i }).catch((e) => alert(String(e)))
    }
  }
  useEffect(() => {
    req.get<number>('/api/theme').then((i) => {
      I(i)
      choose(i)
    })
  }, [])
  useEffect(() => {
    const root = document.documentElement
    Object.entries(palette(preview)).forEach(([k, v]) =>
      root.style.setProperty('--' + k, v),
    )
    root.dataset.dark = String([2, 5].includes(preview))
  }, [preview])
  return (
    <>
      <aside>
        <div className="controls">
          <div className="bar">
            {!s.running ? (
              <button
                className="primary"
                disabled={busy || (!!s.meeting && s.saved !== s.transcript)}
                onClick={async () => {
                  if (
                    s.channel === 'qwen' &&
                    !confirm(
                      '将所选设备的音频发送给阿里云，可能产生转写费用。系统声音包含该设备播放的其他音频。确认已获授权并开始吗？',
                    )
                  )
                    return
                  setBusy(true)
                  try {
                    ref.current = new Session()
                    ref.current.theme = palette(preview)
                    ref.current.channel = s.channel
                    ref.current.audio = s.audio
                    ref.current.notify = s.notify
                    await ref.current.start()
                  } catch (e) {
                    alert(String(e))
                  } finally {
                    setBusy(false)
                  }
                }}
              >
                <svg
                  className="wave"
                  width="28"
                  height="28"
                  viewBox="0 0 28 28"
                  aria-hidden="true"
                >
                  <path
                    d="M2 12v4m6-9v14m6-18v22m6-17v12m6-8v4"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="2.3"
                    strokeLinecap="round"
                  />
                </svg>{' '}
                开启会议
              </button>
            ) : (
              <>
                <button onClick={() => s.pause()}>
                  {s.paused ? '继续' : '暂停'}
                </button>
                <button onClick={() => s.connect()}>连接悬浮窗</button>
                <button onClick={() => s.ask(true)}>
                  立即回答 · Ctrl + Alt + J
                </button>
                <button onClick={() => s.stop()}>结束并保存</button>
              </>
            )}
            {s.meeting && !s.running && s.saved !== s.transcript && (
              <button onClick={() => s.save().then(() => s.show())}>
                原文未保存，点击重试
              </button>
            )}
          </div>
          <Source s={s} />
        </div>
        <Foot id={id} choose={choose} />
      </aside>
    </>
  )
}
