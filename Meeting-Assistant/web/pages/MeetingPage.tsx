import { useEffect, useState } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { meetings as api } from '../api/meeting'
import { ROUTES as R } from '../constants/routes'
import {
  fields,
  type Answer,
  type Category,
  type Detail,
  type Summary,
} from '../types/meeting'
import Home from './Home'
import LiveMeeting from './LiveMeeting'
import './meeting.css'

const keys = Object.keys(fields) as (keyof typeof fields)[]
const path = (id: number) => R.meetings + '?id=' + id
const report = (e: unknown) => alert(e instanceof Error ? e.message : String(e))
export default function MeetingPage() {
  const { pathname, search } = useLocation()
  const id = Number(new URLSearchParams(search).get('id'))
  return (
    <div className="salesUI">
      <LiveMeeting />
      <main key={pathname + search}>
        {pathname === R.assistant ? (
          <Home />
        ) : pathname === R.sales ? (
          <Library />
        ) : id ? (
          <Transcript id={id} />
        ) : (
          <Records />
        )}
      </main>
    </div>
  )
}
function Records() {
  const [list, set] = useState<Summary[]>([]),
    [q, query] = useState('')
  useEffect(() => {
    let active = true
    api
      .list(q)
      .then((r) => {
        if (active) set(r)
      })
      .catch(report)
    return () => {
      active = false
    }
  }, [q])
  return (
    <>
      <h1>会议记录</h1>
      <input
        placeholder="搜索标题或原文"
        value={q}
        onChange={(e) => query(e.target.value)}
      />
      {list.map((m) => (
        <article key={m.id}>
          <Link to={path(m.id)}>{m.title}</Link>
        </article>
      ))}
    </>
  )
}
function Transcript({ id }: { id: number }) {
  const [record, set] = useState<Detail>()
  useEffect(() => {
    api.read(id).then(set).catch(report)
  }, [id])
  return (
    <div className="detail">
      <header>
        <h2>{record?.meeting.title}</h2>
        <Link to={R.assistant}>知识库首页</Link>
      </header>
      {record?.meeting.audio && <audio controls src={api.url(id, 'audio')} />}
      <p>{record?.transcript}</p>
    </div>
  )
}
function Library() {
  const [rows, set] = useState<Answer[]>([]),
    [q, query] = useState(''),
    [key, choose] = useState(''),
    [cats, suggest] = useState<Category[]>([]),
    [hits, match] = useState<Answer[]>([])
  useEffect(() => {
    api.library().then(set).catch(report)
  }, [])
  const questions = [
    ...new Set(
      [
        ...hits,
        ...rows.filter((a) => JSON.stringify(a.content).includes(q)),
      ].map((a) => a.content.question!),
    ),
  ]
  const current = questions.includes(key) ? key : questions[0]
  return (
    <>
      <h1>销售知识库</h1>
      <input
        placeholder="查找问题、回答、场景或分类"
        value={q}
        onChange={(e) => {
          query(e.target.value)
          match([])
        }}
      />
      <div className="bar">
        <button
          disabled={!q}
          onClick={() => api.search(q).then(match).catch(report)}
        >
          语义检索
        </button>
        <button
          disabled={!rows.length}
          onClick={() =>
            api
              .categories()
              .then((r) => suggest(r.items))
              .catch(report)
          }
        >
          建议分类
        </button>
      </div>
      <div className="split">
        <section>
          {questions.map((k) => (
            <article key={k}>
              <button onClick={() => choose(k)}>{k}</button>
            </article>
          ))}
          {!questions.length && '暂无匹配的已审核案例'}
        </section>
        <section>
          <h2>{current}</h2>
          {rows
            .filter((a) => a.content.question === current)
            .map((a) => {
              const cat = cats.find((c) => c.id === a.id)
              return (
                <article key={a.id}>
                  {keys.slice(1).map(
                    (k) =>
                      a.content[k] && (
                        <p key={k}>
                          <strong>{fields[k]}</strong>　{a.content[k]}
                        </p>
                      ),
                  )}
                  <Link to={path(a.meetingId)}>查看原文</Link>　
                  {
                    {
                      READY: '语义可用',
                      FAILED: '向量失败',
                      PENDING: '建立索引中',
                    }[a.indexState ?? '']
                  }
                  {cat && (
                    <button
                      onClick={() =>
                        api
                          .change(a.meetingId, [
                            {
                              ...a,
                              content: { ...a.content, category: cat.category },
                            },
                          ])
                          .then(async () => {
                            set(await api.library())
                            suggest(cats.filter((c) => c !== cat))
                          })
                          .catch(report)
                      }
                    >
                      采用分类「{cat.category}」
                    </button>
                  )}
                </article>
              )
            })}
        </section>
      </div>
    </>
  )
}
