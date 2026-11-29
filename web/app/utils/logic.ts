// Pure helpers shared by the pages (unit tested in tests/logic.test.ts).
import type { Category, EditLock, ListItem, Product, Translations } from '~/types'
import matching from '../../i18n/matching.json'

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

/**
 * Rayons in a shop's walk order: the list's own order first, then any rayon it does not mention
 * (e.g. created later) in the default order. `order` is renumbered so groupByCategory follows it.
 */
export function orderCategories(categories: Category[], aisleOrder?: string[] | null): Category[] {
  const byDefault = [...categories].sort((a, b) => a.order - b.order || a.name.localeCompare(b.name))
  if (!aisleOrder?.length) return byDefault
  const rank = new Map(aisleOrder.map((id, i) => [id, i]))
  const listed = byDefault.filter(c => rank.has(c.id)).sort((a, b) => rank.get(a.id)! - rank.get(b.id)!)
  const rest = byDefault.filter(c => !rank.has(c.id))
  return [...listed, ...rest].map((c, i) => ({ ...c, order: i }))
}


/** Ignored words and plural endings of every language in i18n/matching.json, used together. */
interface MatchingRules { stopWords: Set<string>; pluralEndings: string[] }
export function matchingRules(config: Record<string, unknown> = matching): MatchingRules {
  const langs = Object.entries(config).filter(([k, v]) => !k.startsWith('$') && v && typeof v === 'object')
    .map(([, v]) => v as { stopWords?: string[]; pluralEndings?: string[] })
  return {
    stopWords: new Set(langs.flatMap(l => l.stopWords ?? []).map(normalize)),
    // Longest first, so a longer ending is removed before a shorter one it contains.
    pluralEndings: [...new Set(langs.flatMap(l => l.pluralEndings ?? []))].sort((a, b) => b.length - a.length),
  }
}
const RULES = matchingRules()

/** Words of a text, accent- and case-free, roughly singular ("bières" → "biere"), without small words. */
export function words(text: string, rules: MatchingRules = RULES): string[] {
  return normalize(text).split(/[^a-z0-9]+/)
    .filter(w => w.length > 1 && !rules.stopWords.has(w))
    .map((w) => {
      const end = rules.pluralEndings.find(e => w.length > e.length + 2 && w.endsWith(e))
      return end ? w.slice(0, -end.length) : w
    })
}

/**
 * Catalog products that are probably what was just scanned: every word of the product's name appears
 * in what the database says about the scan (name, generic name, brand, categories). Best matches first.
 */
export function likelyDuplicates<T extends Pick<Product, 'name'>>(products: T[], scanTexts: (string | null | undefined)[], max = 3): T[] {
  const scan = new Set(words(scanTexts.filter(Boolean).join(' ')))
  if (!scan.size) return []
  const scored: { p: T; score: number }[] = []
  for (const p of products) {
    const own = words(p.name)
    if (own.length && own.every(w => scan.has(w))) scored.push({ p, score: own.length })
  }
  return scored.sort((a, b) => b.score - a.score).slice(0, max).map(s => s.p)
}

/** "Menu du jour": a list entry that leaves the choice of the meal to the shopper. */
export const MENU_PRODUCT_NAME = 'Menu du jour'
export function isMenuProduct(p: Pick<Product, 'name'> | undefined): boolean {
  return !!p && normalize(p.name) === normalize(MENU_PRODUCT_NAME)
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
