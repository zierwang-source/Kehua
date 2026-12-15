export class Captions {
  private items = new Map<
    string,
    { text: string; final: boolean; stamp: string }
  >()
  private prefix: string
  private started?: number
  constructor(prefix: string, started?: number) {
    this.prefix = prefix
    this.started = started
  }
  update(v: { id: string; text: string; final: boolean }) {
    const old = this.items.get(v.id)
    const seconds = Math.max(
      0,
      Math.floor((Date.now() - (this.started ?? 0)) / 1000),
    )
    const stamp =
      old?.stamp ??
      (this.started === undefined
        ? ''
        : String(Math.floor(seconds / 60)).padStart(2, '0') +
          ':' +
          String(seconds % 60).padStart(2, '0') +
          ' ')
    if (!old?.final) this.items.set(v.id, { ...v, stamp })
    return [
      this.prefix,
      ...Array.from(this.items.values(), (x) =>
        x.text ? x.stamp + x.text : '',
      ),
    ]
      .filter(Boolean)
      .join('\n')
  }
}
