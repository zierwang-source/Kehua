import type { Answer } from '../types/meeting'

// Map spoken descriptions to a business problem and a condition independently.
// Only approved rows supply answers. A missing case must go to semantic search.
export type SalesSignal = {
  query: string
  topic: RegExp
  condition?: RegExp
  clarify?: boolean
}

export function salesSignal(
  line: string,
  previous: string,
): SalesSignal | undefined {
  const text = line.replace(/[\s，。！？、,.!?啊呃嗯]/g, '')
  const prior = previous.slice(-160)
  const context = prior + text
  const price = /便宜|低价|价格|价钱|省钱|成本/
  const quality = /质量|品质|品相|档次|好货/
  const online = /网上|线上|电商|网购|平台价|拼多多|淘宝/
  const quote = /报价|价目表|价格表|价单/
  const decline = /下滑|下降|掉量|减少|少了|降了|用量小|拿得少|用得少/
  const goods = /油.{0,8}米|米.{0,8}油|进货量|采购量|补货量|拿货量/
  const demand =
    /生意.{0,6}(差|淡|不好)|客流.{0,5}(少|降)|用的少|用得少|用量.{0,6}(少|降)|店.{0,8}销量.{0,6}下降/
  const loss =
    /被.{0,6}(撬|抢走|挖走|截胡|竞品切换|同行替换)|转单|换到别家|改从别家/
  if (
    goods.test(context) &&
    (decline.test(text) || demand.test(text)) &&
    !/整体业绩|月度汇报/.test(text)
  ) {
    const reduced = demand.test(text)
    return {
      query: reduced
        ? '老客户进货减少，门店自身用量下降，怎么跟进'
        : '老客户进货量下降，如何区分用量下降与转单',
      topic: /进货量下降|采购量下降|拿货减少/,
      condition: reduced
        ? /门店整体销量|自身用量|没有转单/
        : /转单迹象|采购去向/,
      clarify: reduced,
    }
  }
  if (loss.test(text) && !/防止|避免|没有.{0,4}被撬/.test(text))
    return {
      query: '老客户的品项被同行抢走，如何挽回',
      topic: /撬走|抢走|挽回流失/,
    }
  if (online.test(text) && /比价|对比|便宜|没.{0,2}优势|贵|价格低/.test(text))
    return {
      query: '客户拿网上价格对比，本地怎么谈',
      topic: /网上|线上比价|电商/,
      condition: /售后|凭证|资料/.test(text) ? /售后|凭证/ : /非标|干杂/,
    }
  if (
    quote.test(context) &&
    /报价.{0,6}看了没|看了.{0,12}(报价|区别|差不多)|看过.{0,10}(没|不)|没回|没下文|没动静|不下单|没反应|有需要.{0,6}(找|联系)/.test(
      text,
    )
  )
    return {
      query: '客户看过报价后没有下单，如何跟进',
      topic: /报价单.*(下单|跟|回复)|报价后/,
    }
  if (
    price.test(text) &&
    quality.test(text) &&
    /又|还要|也要|既|同时|兼顾|还想|只用/.test(text)
  )
    return {
      query: '客户既要低价又要品质，怎样确认底线并给出可比较的选择',
      topic: /低价.*品|品质.*价|质量.*价|便宜.*好/,
    }
  if (
    /稳住|稳老|守住|先保|先维护|优先维护/.test(text) &&
    /新开|开新|开发新|拓新/.test(context) &&
    /客户|老店|老客/.test(context)
  )
    return {
      query: '维护老客户和开发新客户怎么分配时间',
      topic: /新客户.*维护|开新.*维护|维护.*开发/,
      condition: /核心|风险/,
    }
  if (
    !quote.test(prior) &&
    !/账期|赊账|不愿试|不接受|预算|不能降价/.test(text) &&
    (/固定.{0,5}(供应|供货|合作|拿货)|一直.{0,6}(一家|同一家).{0,5}(拿|买|进)|不想.{0,6}(换供应|分两家|东一家)/.test(
      text,
    ) ||
      (/固定.{0,5}(供应|供货|合作)/.test(prior) &&
        /不考虑更换|太麻烦|不想换/.test(text)))
  )
    return {
      query: '客户有固定供应商，如何切入',
      topic: /固定供应|固定供货|换供应/,
      condition: /促销|只看价格|看重价格|在意价格|在乎价格/.test(text)
        ? /看重价格|促销/
        : /试样|试新品/.test(text)
          ? /试新品|试样/
          : /一家|配齐/,
    }
}

export function resolveSignal(signal: SalesSignal, rows: Answer[]) {
  const found = rows.filter((a) => signal.topic.test(a.content.question ?? ''))
  const best =
    found.find((a) => signal.condition?.test(a.content.condition ?? '')) ??
    found[0]
  if (!best) return []
  return [
    best,
    ...found.filter(
      (a) => a !== best && a.content.question === best.content.question,
    ),
  ]
}
