// Pure helpers shared by the pages (unit tested in tests/logic.test.ts).
import type { Category, EditLock, ListItem, Product, Translations } from '~/types'

export function localName(doc: { name: string; translations?: Translations }, locale: string): string {
  return doc.translations?.[locale]?.trim() || doc.name
}

export function isLow(p: Pick<Product, 'tracked' | 'stock' | 'min'>): boolean {
  // A minimum of 0 means "tracked, never alert".
  return p.tracked && p.stock < p.min
}

export function restockQuantity(p: Pick<Product, 'stock' | 'min'>, factor = 2): number {
  return Math.max(1, Math.ceil(p.min * factor - p.stock))
}

/** Stock bar width: stock against twice the minimum, like the design. */
export function stockPercent(p: Pick<Product, 'stock' | 'min'>): number {
  return Math.min(100, Math.round((100 * p.stock) / Math.max(1, p.min * 2)))
}

export function isLockedByOther(lock: EditLock | null | undefined, userId: string, now = Date.now()): boolean {
  return !!lock && lock.userId !== userId && new Date(lock.expiresAt).getTime() > now
}

export interface Section<T> { category: Category; items: T[] }

/** Groups rows by category, in the category (store walking) order; empty categories are left out. */
export function groupByCategory<T>(rows: T[], categories: Category[], categoryOf: (row: T) => string | undefined): Section<T>[] {
  const sorted = [...categories].sort((a, b) => a.order - b.order || a.name.localeCompare(b.name))
  const known = new Set(sorted.map(c => c.id))
  const sections = sorted.map(category => ({ category, items: rows.filter(r => categoryOf(r) === category.id) }))
  const orphans = rows.filter(r => !known.has(categoryOf(r) ?? ''))
  if (orphans.length) sections.push({ category: { id: '_other', kind: 'category', name: '—', order: 9999 }, items: orphans })
  return sections.filter(s => s.items.length > 0)
}

export function normalize(value: string): string {
  return value.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/[’`]/g, "'").replace(/[\s_-]+/g, ' ').trim()
}

export function findProductByName(products: Product[], name: string): Product | undefined {
  const key = normalize(name)
  return products.find(p => normalize(p.name) === key)
}

export interface ShopProgress { total: number; done: number; missing: number; remaining: number; percent: number }

export function shopProgress(items: ListItem[]): ShopProgress {
  const total = items.length
  const done = items.filter(i => i.done).length
  const missing = items.filter(i => i.missing).length
  const remaining = total - done - missing
  return { total, done, missing, remaining, percent: total ? Math.round((100 * (done + missing)) / total) : 0 }
}

export function initials(name: string | undefined): string {
  return (name ?? '?').trim().charAt(0).toUpperCase() || '?'
}

export function formatQty(q: number): string {
  return Number.isInteger(q) ? String(q) : q.toLocaleString(undefined, { maximumFractionDigits: 2 })
}
