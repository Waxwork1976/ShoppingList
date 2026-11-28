import { describe, expect, it } from 'vitest'
import { findProductByName, groupByCategory, isLockedByOther, isLow, localName, restockQuantity, shopProgress, stockPercent } from '../app/utils/logic'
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
