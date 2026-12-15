export const fields = {
  question: '标准问题',
  answer: '同事回答',
  condition: '适用条件',
  exclusion: '不适用条件',
  script: '可直接说',
  reasoning: '判断思路',
  action: '下一步',
  speaker: '发言人',
  original: '原始提问',
  context: '客户背景',
  attempts: '已做动作',
  feedback: '客户反馈',
  followUp: '同事追问',
  inference: 'AI 推断与待核实',
  aliases: '其他问法',
  category: '分类',
}
export type Content = Partial<Record<keyof typeof fields, string>> & {
  evidence?: number[]
}
export type Answer = {
  id?: number
  meetingId: number
  version: number
  status: string
  indexState?: string
  content: Content
}
export type Summary = {
  id: number
  title: string
  createdAt: string
  duration: number
  status: string
  count: number
  error?: string
  audio: boolean
  version: number
}
export type Detail = { meeting: Summary; transcript: string; answers: Answer[] }
export type Category = { id: number; category: string }
export type Display = {
  transcript: string
  question: string
  answer: string
  status: string
  paused: boolean
}
