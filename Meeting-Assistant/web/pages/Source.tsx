import { useEffect, useState } from 'react'
import request from '../api/request'
import type { Session } from '../utils/meetingSession'
type Profile = {
  name: string
  host?: string
  embedding?: string
  url?: string
  chat?: string
}
type Config = {
  voice: string
  dialog: string
  profiles: Profile[]
  ima: boolean
  qwen: boolean
  deep: boolean
  host: string
  embedding: string
  chat: string
  devices: { id: string; name: string; mic: boolean }[]
}
export default function Source({ s }: { s: Session }) {
  const [cfg, set] = useState<Config>(),
    [message, tell] = useState('')
  const [edit, F] = useState<{ kind: string; p?: Profile }>()
  const refresh = () =>
    request
      .get<Config>('/api/settings')
      .then(set)
      .catch((e) => tell(String(e)))
  useEffect(() => {
    void refresh()
  }, [])
  const allow = () =>
    !!cfg?.qwen &&
    confirm(
      '将所选设备的音频发送给阿里云实时转写，可能产生费用。系统声音包含该设备播放的其他音频。请确认已获得录音及处理授权。继续吗？',
    )
  function select(key: 'mic' | 'output') {
    const mic = key === 'mic'
    return (
      <label>
        {mic ? '麦克风' : '播放设备'}{' '}
        <select
          disabled={s.running && !s.paused}
          value={s.audio[key]}
          onChange={(e) => {
            s.audio[key] = e.target.value
            s.show()
          }}
        >
          <option value="">系统默认</option>
          {cfg?.devices
            .filter((x) => x.mic === mic)
            .map((x) => (
              <option key={x.id} value={x.id}>
                {x.name}
              </option>
            ))}
        </select>
      </label>
    )
  }
  return (
    <>
      <div className="bar">
        <label>
          语音识别{' '}
          <select
            value={s.channel}
            onChange={(e) => {
              if (e.target.value === 'qwen' && s.running && !allow()) return
              s.switchSource(e.target.value)
            }}
          >
            <option value="ima">ima</option>
            <option value="qwen" disabled={!cfg?.qwen}>
              {cfg?.voice} · 计费
            </option>
          </select>
        </label>
        {s.channel === 'ima' && cfg && !cfg.ima && (
          <span>未在默认位置找到 ima。可手动打开，或配置 Qwen 后切换。</span>
        )}
        {s.channel === 'qwen' && (
          <>
            <select
              aria-label="采集范围"
              disabled={s.running && !s.paused}
              value={s.audio.mode}
              onChange={(e) => {
                s.audio.mode = e.target.value
                s.show()
              }}
            >
              <option value="system">仅系统声音</option>
              <option value="mic">仅麦克风</option>
              <option value="both">系统声音和麦克风</option>
            </select>
            {s.audio.mode !== 'mic' && select('output')}
            {s.audio.mode !== 'system' && select('mic')}
            <button onClick={refresh}>刷新设备</button>
            {s.running && !s.paused && !s.stream && (
              <button
                onClick={() => {
                  s.audioStart()
                  s.show()
                }}
              >
                重新连接转写
              </button>
            )}
            <span>暂停后可更换设备。结束或暂停即停止发送音频。</span>
          </>
        )}
      </div>
      {(['voice', 'dialog'] as const).map((kind) => (
        <div className="providers" key={kind}>
          <div>
            <b>{kind === 'voice' ? '语音识别供应商' : '对话模型供应商'}</b>
            <button
              aria-label={
                kind === 'voice' ? '添加语音识别供应商' : '添加对话模型供应商'
              }
              onClick={() => F({ kind })}
            >
              ＋
            </button>
          </div>
          {kind === 'voice' && (
            <button onClick={() => s.switchSource('ima')}>
              <i>i</i>ima<small>{s.channel === 'ima' ? '● 使用中' : ''}</small>›
            </button>
          )}
          {cfg?.profiles
            .filter((p) => p.name.startsWith(kind + '/'))
            .map((p) => {
              const name = p.name.slice(kind.length + 1)
              const enabled =
                kind === 'voice' ? cfg.qwen && s.channel === 'qwen' : cfg.deep
              return (
                <button key={name} onClick={() => F({ kind, p })}>
                  <i>{name[0]}</i>
                  {name}
                  <small>
                    {cfg[kind] === name && enabled ? '● 使用中' : ''}
                  </small>
                  ›
                </button>
              )
            })}
        </div>
      ))}
      {edit && cfg && (
        <dialog
          ref={(el) => {
            if (el && !el.open) el.showModal()
          }}
          onCancel={() => F(undefined)}
        >
          <h2>{edit.kind === 'voice' ? '语音识别供应商' : '对话模型供应商'}</h2>
          <form
            onSubmit={async (e) => {
              e.preventDefault()
              const data = Object.fromEntries(new FormData(e.currentTarget))
              if (
                data.embedding &&
                data.embedding !== cfg.embedding &&
                !confirm('切换向量模型会重建索引并产生费用，继续吗？')
              )
                return
              if (s.running && edit.kind === 'voice') {
                alert('请结束会议后再更换供应商配置')
                return
              }
              try {
                set(
                  await request.post<Config>('/api/settings', {
                    ...data,
                    kind: edit.kind,
                  }),
                )
                F(undefined)
                tell(
                  edit.kind === 'voice'
                    ? '配置已保存，可在语音识别中选择。'
                    : '已启用对话模型',
                )
              } catch (err) {
                alert(String(err))
              }
            }}
          >
            <label>
              名称
              <input
                required
                name="name"
                readOnly={!!edit.p}
                defaultValue={edit.p?.name.split('/').slice(1).join('/')}
              />
            </label>
            {edit.kind === 'voice' ? (
              <>
                <p>支持百炼 Qwen 实时转写协议。ima 无需配置密钥。</p>
                <label>
                  百炼域名
                  <input
                    required
                    name="host"
                    defaultValue={edit.p?.host || cfg.host}
                  />
                </label>
                <label>
                  向量模型（1024 维）
                  <input
                    required
                    name="embedding"
                    defaultValue={edit.p?.embedding || cfg.embedding}
                  />
                </label>
              </>
            ) : (
              <>
                <label>
                  兼容 OpenAI 的完整对话接口地址
                  <input
                    required
                    type="url"
                    name="url"
                    defaultValue={
                      edit.p?.url || 'https://api.deepseek.com/chat/completions'
                    }
                  />
                </label>
                <label>
                  模型名称
                  <input
                    required
                    name="chat"
                    defaultValue={edit.p?.chat || cfg.chat}
                  />
                </label>
              </>
            )}
            <label>
              API Key
              <input
                type="password"
                name={edit.kind === 'voice' ? 'Qwen' : 'DeepSeek'}
                autoComplete="new-password"
                placeholder="已有密钥且地址不变时可留空"
              />
            </label>
            <button type="button" onClick={() => F(undefined)}>
              取消
            </button>
            <button className="primary">保存并启用配置</button>
          </form>
        </dialog>
      )}
      {message && <p role="status">{message}</p>}
    </>
  )
}
