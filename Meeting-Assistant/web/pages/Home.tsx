import { useState, useEffect, useRef } from 'react'
import { Link } from 'react-router-dom'
import { meetings as api } from '../api/meeting'
import req from '../api/request'
import type { Answer } from '../types/meeting'
import { ROUTES as R } from '../constants/routes'
export const themes = [
  [
    '瓷白 · 墨蓝',
    'F3F6FA E6EEF7 192D49 314C70 FFFFFF 17273B 647385 305A85 E5F0FC F6F9FC',
  ],
  [
    '羊绒 · 赤陶',
    'FAF6EF EFE6D9 934432 B76343 FFFFFF 332923 79675F 924431 F9E8DC FBF9F5',
  ],
  [
    '深松 · 香槟',
    '193930 0F2522 EBD3A7 F9E9C9 223B31 172D28 586D66 256254 E1EFEB F6F9F8',
  ],
  [
    '珍珠 · 黑莓',
    'FBF7FA F1E4EA 482438 713950 FFFFFF 31212B 79646E 853D5A F7E6EE FBF8FA',
  ],
  [
    '钛银 · 电光蓝',
    'F7F8FA E9EBEF 171A21 393F49 FFFFFF 191D25 606A77 145AD2 E3EDFF F6F7F9',
  ],
  [
    '午夜 · 琥珀',
    '252536 161722 F0A951 FFCD7F 2B2117 242430 696973 845016 FCEBCD FAFAF9',
  ],
]
export function palette(i: number) {
  return Object.fromEntries(
    themes[i][1]
      .split(' ')
      .map((v, j) => [
        'side base btn end fg ink muted accent sel row'.split(' ')[j],
        '#' + v,
      ]),
  )
}
function chip(i: number) {
  let p = palette(i)
  return (
    <i
      className="chip"
      style={{
        background:
          'linear-gradient(90deg,' +
          p.base +
          ' 33%,' +
          p.btn +
          ' 33% 66%,' +
          (i === 2 || i === 5 ? p.side : p.accent) +
          ' 66%)',
      }}
    />
  )
}
export function Foot({
  id,
  choose,
}: {
  id: number
  choose: (i: number, save?: boolean) => void
}) {
  const [menu, set] = useState(''),
    ref = useRef<HTMLElement>(null)
  useEffect(() => {
    if (!menu) return
    const close = (e: Event) => {
      if (
        e instanceof KeyboardEvent
          ? e.key === 'Escape'
          : !ref.current?.contains(e.target as Node)
      ) {
        choose(id)
        set('')
      }
    }
    document.addEventListener('pointerdown', close)
    document.addEventListener('keydown', close)
    return () => {
      document.removeEventListener('pointerdown', close)
      document.removeEventListener('keydown', close)
    }
  }, [id, choose, menu])
  return (
    <footer ref={ref}>
      <button onClick={() => set(menu === 'manage' ? '' : 'manage')}>
        ☰　管理
      </button>
      <button
        aria-expanded={menu === 'color'}
        onClick={() => {
          choose(id)
          set(menu === 'color' ? '' : 'color')
        }}
      >
        {chip(id)}配色　⌃
      </button>
      {menu === 'manage' && (
        <div className="pop manage" onClick={() => set('')}>
          <Link to="/">知识库首页</Link>
          <Link to={R.meetings}>会议记录</Link>
          <Link to={R.sales}>检索与分类</Link>
        </div>
      )}
      {menu === 'color' && (
        <div className="pop colors" onMouseLeave={() => choose(id)}>
          <b>界面配色</b>
          {themes.map(([name], i) => (
            <button
              key={name}
              aria-pressed={i === id}
              onFocus={() => choose(i)}
              onMouseEnter={() => choose(i)}
              onClick={() => {
                choose(i, true)
                set('')
              }}
            >
              {chip(i)}
              {name}
              <span>{i === id ? '✓' : ''}</span>
            </button>
          ))}
        </div>
      )}
    </footer>
  )
}
function Upload({ close }: { close: () => void }) {
  const [file, set] = useState<File>(),
    [mode, M] = useState('append'),
    [data, D] = useState<any>(),
    [msg, T] = useState(''),
    [busy, B] = useState(false)
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    dialog.current?.showModal()
  }, [])
  async function run(f: File, m: string, commit = false) {
    B(true)
    T('')
    try {
      const result = await req.upload<any>(
        '/api/import/' + m + '/' + (commit ? 'apply/' + data.hash : 'preview'),
        (() => {
          const b = new FormData()
          b.append('file', f)
          return b
        })(),
      )
      D(result)
    } catch (e) {
      D(undefined)
      T(String(e))
    } finally {
      B(false)
    }
  }
  return (
    <dialog
      ref={dialog}
      onCancel={(e) => {
        e.preventDefault()
        if (!busy) close()
      }}
    >
      <h2>上传 Q&A 对</h2>
      <p>选择 .xlsx，需包含问题和回答。缺答转待审，标记移出的行跳过。</p>
      {!data?.done && (
        <>
          <input
            disabled={busy}
            type="file"
            accept=".xlsx"
            onChange={(e) => {
              const f = e.target.files?.[0]
              if (f) {
                set(f)
                D(undefined)
                void run(f, mode)
              }
            }}
          />
          <select
            disabled={busy}
            value={mode}
            onChange={(e) => {
              M(e.target.value)
              D(undefined)
              if (file) void run(file, e.target.value)
            }}
          >
            <option value="append">追加，保留不同回答</option>
            <option value="replace">覆盖匹配项，保留其他问答</option>
          </select>
        </>
      )}
      {data && (
        <>
          <p>
            {data.done ? '已完成' : '导入预览'}　新增 {data.add}　更新{' '}
            {data.update}　其中待审 {data.draft}　跳过 {data.skip}
          </p>
          <div className="preview">
            {data.rows.map((r: any, i: number) => (
              <article key={i}>
                <b>
                  {r.action}　{r.q}
                </b>
                {r.old && <p>原回答　{r.old}</p>}
                <p>{r.a || '待补充'}</p>
              </article>
            ))}
          </div>
        </>
      )}
      <p role="status">{busy ? '正在处理…' : msg}</p>
      <button disabled={busy} onClick={close}>
        {data?.done ? '完成' : '取消'}
      </button>
      {data && !data.done && file && (
        <button
          className="primary"
          disabled={busy || !data.rows.length}
          onClick={() => run(file, mode, true)}
        >
          确认导入
        </button>
      )}
    </dialog>
  )
}
export default function Home() {
  const [rows, set] = useState<Answer[]>([]),
    [q, Q] = useState(''),
    [open, O] = useState(false),
    [active, A] = useState(0),
    [pick, P] = useState<Answer>(),
    [upload, U] = useState(false),
    [err, E] = useState('')
  const input = useRef<HTMLInputElement>(null),
    search = useRef<HTMLDivElement>(null),
    list = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const refresh = () =>
      api
        .library()
        .then((v) => {
          set(v)
          E('')
        })
        .catch((e) => E(String(e)))
    void refresh()
    window.addEventListener('focus', refresh)
    return () => window.removeEventListener('focus', refresh)
  }, [upload])
  const term = q.trim().toLowerCase(),
    hits = rows
      .filter((x) =>
        term
          .split(/\s+/)
          .every((k) =>
            [
              x.content.question,
              x.content.aliases,
              x.content.condition,
              x.content.answer,
            ]
              .join(' ')
              .toLowerCase()
              .includes(k),
          ),
      )
      .sort(
        (a, b) =>
          Number(b.content.question?.includes(term)) -
          Number(a.content.question?.includes(term)),
      )
  const options = hits.slice(0, 7)
  function select(x: Answer) {
    P(x)
    O(false)
  }
  useEffect(() => {
    if (open) input.current?.focus()
  }, [open])
  return (
    <>
      {pick ? (
        <div className="detail">
          <header>
            <h2>{pick.content.question}</h2>
            <button onClick={() => P(undefined)}>‹　返回</button>
          </header>
          <h3>答案</h3>
          {rows
            .filter((x) => x.content.question === pick.content.question)
            .sort((x, y) => Number(y.id === pick.id) - Number(x.id === pick.id))
            .map((x) => (
              <article key={x.id}>
                {x.content.condition && <small>{x.content.condition}</small>}
                <p>{x.content.answer}</p>
                <Link to={R.meetings + '?id=' + x.meetingId}>查看出处</Link>
              </article>
            ))}
        </div>
      ) : null}
      <div hidden={!!pick} className="home">
        <header>
          <h1>知识库</h1>
          <div
            ref={search}
            className={'search ' + (open || q ? 'wide' : '')}
            onBlur={(e) => {
              if (!e.currentTarget.contains(e.relatedTarget)) O(false)
            }}
          >
            <button
              aria-label="搜索知识库"
              onClick={() => {
                O(true)
                input.current?.focus()
              }}
            >
              <svg
                width="22"
                height="22"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.8"
              >
                <circle cx="10" cy="10" r="7" />
                <path d="M15 15L22 22" />
              </svg>
            </button>
            <input
              ref={input}
              aria-label="搜索问题"
              role="combobox"
              aria-expanded={open && !!term}
              aria-controls="suggest"
              aria-activedescendant={'opt' + active}
              placeholder="搜索问题"
              value={q}
              onFocus={() => O(true)}
              onChange={(e) => {
                Q(e.target.value)
                A(0)
                O(true)
                if (list.current) list.current.scrollTop = 0
              }}
              onKeyDown={(e) => {
                if (e.nativeEvent.isComposing) return
                if (e.key === 'Escape') {
                  Q('')
                  O(false)
                  input.current?.blur()
                }
                if (e.key === 'Enter' && options[active])
                  select(options[active])
                if (['ArrowDown', 'ArrowUp'].includes(e.key)) {
                  e.preventDefault()
                  A(
                    Math.max(
                      0,
                      Math.min(
                        options.length - 1,
                        active + (e.key === 'ArrowDown' ? 1 : -1),
                      ),
                    ),
                  )
                }
              }}
            />
            {q && (
              <button
                aria-label="清空"
                onClick={() => {
                  Q('')
                  input.current?.focus()
                }}
              >
                ×
              </button>
            )}
            {open && term && (
              <div id="suggest" role="listbox" className="pop">
                {options.map((x, i) => (
                  <button
                    role="option"
                    id={'opt' + i}
                    aria-selected={i === active}
                    key={x.id}
                    onMouseEnter={() => A(i)}
                    onClick={() => select(x)}
                  >
                    {x.content.question}
                  </button>
                ))}
                {!options.length && '没有匹配的问题'}
              </div>
            )}
          </div>
          <button className="upload" onClick={() => U(true)}>
            ＋　上传 Q&A 对
          </button>
        </header>
        <div className="questions" ref={list}>
          {err || (!hits.length && '暂无匹配的问答')}
          {hits.map((x, i) => (
            <button key={x.id} onClick={() => select(x)}>
              <small>{String(i + 1).padStart(2, '0')}</small>
              {x.content.question}
              <span>›</span>
            </button>
          ))}
        </div>
      </div>
      {upload && <Upload close={() => U(false)} />}
    </>
  )
}
