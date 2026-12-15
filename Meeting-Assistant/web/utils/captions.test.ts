import { test } from 'node:test'
import assert from 'node:assert/strict'
import { Captions } from './captions.ts'
test('半句覆盖、定稿锁定、不同语句保留顺序，切换前的原文保留', () => {
  const c = new Captions('00:01 原文')
  const update = (id: string, text: string, final = false) =>
    c.update({ id, text, final })
  update('a', '客户')
  update('a', '客户有固定')
  update('b', '怎么谈')
  update('a', '客户已有固定供应商', true)
  assert.equal(
    update('a', '客户有固定'),
    '00:01 原文\n客户已有固定供应商\n怎么谈',
  )
})
