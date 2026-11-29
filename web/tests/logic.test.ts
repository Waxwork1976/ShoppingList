import { describe, expect, it } from 'vitest'
import { findProductByName, groupByCategory, isLockedByOther, isLow, isMenuProduct, likelyDuplicates, matchingRules, words, localName, orderCategories, restockQuantity, shopProgress, stockPercent } from '../app/utils/logic'
import type { Category, ListItem, Product } from '../app/types'

const cat = (id: string, order: number): Category => ({ id, kind: 'category', name: id, order })
const product = (over: Partial<Product>): Product => ({
  id: 'p', kind: 'product', name: 'Pâtes', order: 0, categoryId: 'food', defaultQuantity: 1,
  starred: false, archived: false, tracked: true, stock: 0, min: 0, ...over,
})
const item = (over: Partial<ListItem>): ListItem => ({ id: 'i', listId: 'l', productId: 'p', quantity: 1, done: false, missing: false, updatedAt: '', ...over })

describe('inventory rules (same as the API)', () => {
  it('flags stock under the minimum only', () => {
    expect(isLow(product({ stock: 1, min: 2 }))).toBe(true)
    expect(isLow(product({ stock: 0, min: 1 }))).toBe(true)
    expect(isLow(product({ stock: 0, min: 0 }))).toBe(false)
    expect(isLow(product({ stock: 2, min: 2 }))).toBe(false)
    expect(isLow(product({ tracked: false, stock: 0, min: 3 }))).toBe(false)
  })
  it('restocks back to twice the minimum, at least one', () => {
    expect(restockQuantity({ stock: 1, min: 2 })).toBe(3)
    expect(restockQuantity({ stock: 9, min: 1 })).toBe(1)
  })
  it('caps the stock bar at 100 %', () => {
    expect(stockPercent({ stock: 1, min: 2 })).toBe(25)
    expect(stockPercent({ stock: 10, min: 1 })).toBe(100)
  })
})

describe('list helpers', () => {
  it('groups by store order and drops empty rayons', () => {
    const sections = groupByCategory([item({ id: 'a', productId: 'x' }), item({ id: 'b', productId: 'y' })],
      [cat('drinks', 2), cat('food', 1), cat('pets', 3)], i => (i.productId === 'x' ? 'drinks' : 'food'))
    expect(sections.map(s => s.category.id)).toEqual(['food', 'drinks'])
  })
  it('matches names regardless of accents and case', () => {
    expect(findProductByName([product({ id: 'pates' })], '  PATES ')?.id).toBe('pates')
  })
  it('counts shopping progress', () => {
    expect(shopProgress([item({ done: true }), item({ missing: true }), item({}), item({})]))
      .toEqual({ total: 4, done: 1, missing: 1, remaining: 2, percent: 50 })
  })
  it('honours another person\'s lock until it expires', () => {
    const lock = { userId: 'leo', userName: 'Leo', expiresAt: new Date(Date.now() + 60_000).toISOString() }
    expect(isLockedByOther(lock, 'maya')).toBe(true)
    expect(isLockedByOther(lock, 'leo')).toBe(false)
    expect(isLockedByOther({ ...lock, expiresAt: new Date(Date.now() - 1).toISOString() }, 'maya')).toBe(false)
  })
  it('uses translations when present', () => {
    expect(localName({ name: 'Pâtes', translations: { en: 'Pasta' } }, 'en')).toBe('Pasta')
    expect(localName({ name: 'Pâtes', translations: { en: ' ' } }, 'en')).toBe('Pâtes')
  })
})

describe('walk order per shop', () => {
  const cats = [cat('dairy', 2), cat('veg', 0), cat('meat', 1), cat('bakery', 3)]
  it('uses the default rayon order without a list order', () => {
    expect(orderCategories(cats, null).map(c => c.id)).toEqual(['veg', 'meat', 'dairy', 'bakery'])
  })
  it('follows the list order, then appends rayons it does not mention', () => {
    const ordered = orderCategories(cats, ['dairy', 'veg', 'gone'])
    expect(ordered.map(c => c.id)).toEqual(['dairy', 'veg', 'meat', 'bakery'])
    expect(ordered.map(c => c.order)).toEqual([0, 1, 2, 3])
  })
  it('makes groupByCategory follow the walk order', () => {
    const rows = [{ c: 'veg' }, { c: 'dairy' }]
    expect(groupByCategory(rows, orderCategories(cats, ['dairy', 'veg']), r => r.c).map(s => s.category.id)).toEqual(['dairy', 'veg'])
  })
})

describe('menu du jour', () => {
  it('recognises the menu product whatever the case or accents', () => {
    expect(isMenuProduct({ name: 'Menu du jour' })).toBe(true)
    expect(isMenuProduct({ name: ' menu  du JOUR ' })).toBe(true)
    expect(isMenuProduct({ name: 'Menu enfant' })).toBe(false)
    expect(isMenuProduct(undefined)).toBe(false)
  })
})

describe('duplicates found by a scan', () => {
  const catalog = [{ name: 'Bière blonde' }, { name: 'Vin rouge' }, { name: 'Lait demi-écrémé' }, { name: 'Yoghurt' }, { name: 'Pain' }]
  it('matches a generic name through the categories, plural and accents included', () => {
    expect(likelyDuplicates(catalog, ['Feldschlösschen Original', null, 'Boissons, Boissons alcoolisées, Bières, Bières blondes']).map(p => p.name)).toEqual(['Bière blonde'])
  })
  it('matches through the generic name', () => {
    expect(likelyDuplicates(catalog, ['Emmi Jogurt Vanille', 'Yoghurt à la vanille']).map(p => p.name)).toEqual(['Yoghurt'])
  })
  it('needs every word of the product name', () => {
    expect(likelyDuplicates(catalog, ['Bière ambrée', 'Bières'])).toEqual([])
    expect(likelyDuplicates(catalog, [])).toEqual([])
  })
})

describe('matching rules from i18n/matching.json', () => {
  it('combines every language', () => {
    const rules = matchingRules({ $comment: 'x', fr: { stopWords: ['de'], pluralEndings: ['s'] }, de: { stopWords: ['und'] } })
    expect([...rules.stopWords]).toEqual(['de', 'und'])
    expect(words('Pommes de terre und Rüebli', rules)).toEqual(['pomme', 'terre', 'ruebli'])
  })
  it('ships French, English, German and Italian', () => {
    expect(words('Latte e caffè con zucchero')).toEqual(['latte', 'caffe', 'zucchero'])
    expect(words('Milch mit Honig')).toEqual(['milch', 'honig'])
  })
})
