import type {
  AppSettings, BarcodeLookup, Bootstrap, Catalog, CatalogDoc, Category, FinishResult, ListItem, ListView, Me, Product, PromoView,
  ShoppingList, Template,
} from '~/types'
import { isLockedByOther, isMenuProduct, localName, MENU_PRODUCT_NAME, orderCategories, shopProgress } from '~/utils/logic'

type ListProgress = ReturnType<typeof shopProgress>
import { ApiError, useApi } from './useApi'

const LIST_KEY = 'panier.list'
const HEARTBEAT_MS = 60_000
const POLL_MS = 5_000

let heartbeat: ReturnType<typeof setInterval> | null = null
let poller: ReturnType<typeof setInterval> | null = null
let writeSeq = 0

/** App state shared by every page: catalog, settings, the current list and its edit lock. */
export function usePanier() {
  const api = useApi()
  const { locale, t } = useI18n()

  const me = useState<Me | null>('p.me', () => null)
  const settings = useState<AppSettings | null>('p.settings', () => null)
  const catalog = useState<Catalog>('p.catalog', () => ({ categories: [], products: [], units: [], templates: [] }))
  const lists = useState<ShoppingList[]>('p.lists', () => [])
  const listId = useState<string | null>('p.listId', () => null)
  const view = useState<ListView | null>('p.view', () => null)
  const promos = useState<PromoView | null>('p.promos', () => null)
  const loaded = useState<boolean>('p.loaded', () => false)
  const loadError = useState<string | null>('p.loadError', () => null)
  const toast = useState<string | null>('p.toast', () => null)
  const editing = useState<boolean>('p.editing', () => false)
  const listCounts = useState<Record<string, ListProgress>>('p.listCounts', () => ({}))

  // ---- derived ----
  const products = computed(() => catalog.value.products.filter(p => !p.archived))
  const productById = computed(() => new Map(catalog.value.products.map(p => [p.id, p])))
  const categoryById = computed(() => new Map(catalog.value.categories.map(c => [c.id, c])))
  const categories = computed(() => [...catalog.value.categories].sort((a, b) => a.order - b.order))
  /** Rayons in the current list's walk order (its shop), falling back to the default order. */
  const walkCategories = computed(() => orderCategories(catalog.value.categories, view.value?.list.aisleOrder))
  const items = computed<ListItem[]>(() => view.value?.items ?? [])
  const itemByProduct = computed(() => new Map(items.value.map(i => [i.productId, i])))
  const lock = computed(() => view.value?.list.lock ?? null)
  const readOnly = computed(() => !!me.value && isLockedByOther(lock.value, me.value.id))
  const lockedBy = computed(() => (readOnly.value ? lock.value?.userName ?? '' : ''))
  const otherMembers = computed(() =>
    (settings.value?.household ?? []).filter(m => m.email.toLowerCase() !== me.value?.email.toLowerCase()))

  const name = (doc: { name: string; translations?: Record<string, string> | null } | undefined) =>
    doc ? localName(doc, locale.value) : '?'
  const productName = (id: string) => name(productById.value.get(id))
  const categoryOfItem = (i: ListItem) => productById.value.get(i.productId)?.categoryId

  // ---- loading ----
  async function load(force = false) {
    if (loaded.value && !force) return
    loadError.value = null
    try {
      const b = await api.get<Bootstrap>('/bootstrap')
      me.value = b.me
      settings.value = b.settings
      catalog.value = b.catalog
      lists.value = b.lists
      applyTheme(b.settings.theme)
      const saved = safeStorage(() => localStorage.getItem(LIST_KEY))
      listId.value = [saved, b.settings.defaultListId, b.lists[0]?.listId].find(id => id && b.lists.some(l => l.listId === id)) ?? null
      if (listId.value) await refreshList()
      loaded.value = true
    }
    catch (e) {
      loadError.value = e instanceof ApiError ? e.body.error : 'network'
      throw e
    }
  }

  async function refreshList() {
    if (!listId.value) return
    const seq = writeSeq
    const v = await api.get<ListView>(`/lists/${listId.value}`)
    if (seq === writeSeq) view.value = v
  }

  /** Switches the current list. On an editing page the lock moves with it: released on the old list, taken on the new one. */
  async function selectList(id: string) {
    if (id === listId.value && view.value) return
    const wasEditing = editing.value
    if (wasEditing) await stopEditing()
    if (view.value) listCounts.value = { ...listCounts.value, [view.value.list.listId]: shopProgress(view.value.items) }
    listId.value = id
    safeStorage(() => localStorage.setItem(LIST_KEY, id))
    view.value = null
    await refreshList()
    if (wasEditing) await startEditing()
  }

  /** Item counts of every list, for the list switcher (the current list is always counted live). */
  async function refreshListCounts() {
    const others = lists.value.filter(l => l.listId !== listId.value)
    const views = await Promise.all(others.map(l => api.get<ListView>(`/lists/${l.listId}`).catch(() => null)))
    const next: Record<string, ListProgress> = {}
    for (const v of views) if (v) next[v.list.listId] = shopProgress(v.items)
    listCounts.value = next
  }
  function listProgress(id: string): ListProgress | undefined {
    return id === listId.value && view.value ? shopProgress(view.value.items) : listCounts.value[id]
  }

  // ---- one editor at a time ----
  /** Called by editing pages: takes the lock, renews it every minute, and polls while someone else edits. */
  async function startEditing() {
    editing.value = true
    await tryLock()
    stopTimers()
    heartbeat = setInterval(() => { if (!readOnly.value) void tryLock() }, HEARTBEAT_MS)
    poller = setInterval(() => {
      if (document.visibilityState !== 'visible') return
      if (readOnly.value) void refreshList().then(() => { if (!readOnly.value) void tryLock() })
    }, POLL_MS)
  }

  async function stopEditing() {
    editing.value = false
    stopTimers()
    if (listId.value && lock.value && me.value && lock.value.userId === me.value.id) {
      try { view.value = { ...view.value!, list: await api.del<ShoppingList>(`/lists/${listId.value}/lock`) } }
      catch { /* best effort */ }
    }
  }

  /** Read-only watching (e.g. following the shopper live) without taking the lock. */
  function startWatching() {
    stopTimers()
    poller = setInterval(() => { if (document.visibilityState === 'visible') void refreshList() }, POLL_MS)
  }

  function stopTimers() {
    if (heartbeat) clearInterval(heartbeat)
    if (poller) clearInterval(poller)
    heartbeat = poller = null
  }

  async function tryLock() {
    if (!listId.value || !view.value) return
    try {
      const list = await api.post<ShoppingList>(`/lists/${listId.value}/lock`)
      view.value = { ...view.value, list }
    }
    catch (e) {
      if (e instanceof ApiError && e.status === 409 && e.body.details?.lock) {
        view.value = { ...view.value, list: { ...view.value.list, lock: e.body.details.lock } }
      }
    }
  }

  // ---- list writes (optimistic, last response wins) ----
  async function write(path: string, method: 'post' | 'put' | 'del', body?: unknown, optimistic?: (v: ListView) => void) {
    if (!listId.value || !view.value) return
    if (readOnly.value) { notify(t('lock.readOnly', { name: lockedBy.value })); return }
    const seq = ++writeSeq
    const before = view.value
    if (optimistic) {
      const copy: ListView = { list: { ...before.list }, items: before.items.map(i => ({ ...i })) }
      optimistic(copy)
      view.value = copy
    }
    try {
      const url = `/lists/${listId.value}${path}`
      const res = method === 'post' ? await api.post<ListView>(url, body)
        : method === 'put' ? await api.put<ListView>(url, body)
          : await api.del<ListView>(url)
      if (seq === writeSeq && res) view.value = res
      return res
    }
    catch (e) {
      if (seq === writeSeq) view.value = before
      handleError(e)
      if (e instanceof ApiError && e.body.error === 'locked') await refreshList()
    }
  }

  const setQuantity = (item: ListItem, quantity: number) =>
    write(`/items/${item.id}`, 'put', { quantity }, v => {
      v.items = quantity <= 0 ? v.items.filter(i => i.id !== item.id) : v.items.map(i => (i.id === item.id ? { ...i, quantity } : i))
    })

  /** + on a product row: adds it or raises the quantity. */
  async function increment(productId: string, by = 1) {
    const existing = itemByProduct.value.get(productId)
    if (existing) return setQuantity(existing, existing.quantity + by)
    const res = await write('/items', 'post', { productId, quantity: by })
    if (res) await syncCatalogIfNeeded()
    return res
  }

  function decrement(productId: string) {
    const existing = itemByProduct.value.get(productId)
    if (existing) return setQuantity(existing, existing.quantity - 1)
  }

  async function addByName(text: string, categoryId?: string) {
    const res = await write('/items', 'post', { name: text, categoryId })
    if (res) await syncCatalogIfNeeded()
    return res
  }

  // ---- "Menu du jour": the shopper chooses the meal ----
  const menuProduct = computed(() => catalog.value.products.find(x => !x.archived && isMenuProduct(x)))
  const menuItem = computed(() => (menuProduct.value ? itemByProduct.value.get(menuProduct.value.id) : undefined))
  const isMenuItem = (i: ListItem) => isMenuProduct(productById.value.get(i.productId))

  /** Puts "Menu du jour" on the list once (creating the product the first time). */
  async function addMenu() {
    if (menuItem.value) return
    if (menuProduct.value) return increment(menuProduct.value.id)
    return addByName(MENU_PRODUCT_NAME, categories.value[0]?.id)
  }

  /** The shopper's note on an item, e.g. the dish chosen for "Menu du jour". */
  const setNote = (item: ListItem, note: string) =>
    write(`/items/${item.id}`, 'put', { note: note.trim() }, v => {
      v.items = v.items.map(i => (i.id === item.id ? { ...i, note: note.trim() } : i))
    })

  const toggle = (item: ListItem, what: 'done' | 'missing') =>
    write(`/items/${item.id}/toggle/${what}`, 'post', undefined, v => {
      v.items = v.items.map(i => i.id !== item.id ? i
        : what === 'done' ? { ...i, done: !i.done, missing: false } : { ...i, missing: !i.missing, done: false })
    })

  const addTemplate = (template: Template) => write(`/templates/${template.id}`, 'post')
  const restockLow = () => write('/restock-low', 'post')

  async function finishShopping(): Promise<FinishResult | undefined> {
    if (!listId.value) return
    try {
      const r = await api.post<FinishResult>(`/lists/${listId.value}/finish`)
      view.value = r.view
      await reloadCatalog()
      return r
    }
    catch (e) { handleError(e) }
  }

  async function sendNotice(message?: string) {
    if (!listId.value || !view.value) return
    try {
      const list = await api.post<ShoppingList>(`/lists/${listId.value}/notify`, { message })
      view.value = { ...view.value, list }
      notify(t('notice.sent'))
    }
    catch (e) { handleError(e) }
  }

  // ---- catalog & stock ----
  async function reloadCatalog() {
    const b = await api.get<Bootstrap>('/bootstrap')
    catalog.value = b.catalog
    settings.value = b.settings
    lists.value = b.lists
  }

  async function syncCatalogIfNeeded() {
    if (items.value.some(i => !productById.value.has(i.productId))) await reloadCatalog()
  }

  function replaceProduct(p: Product) {
    catalog.value = { ...catalog.value, products: catalog.value.products.map(x => (x.id === p.id ? p : x)) }
  }

  async function setStock(p: Product, change: { stock?: number; min?: number; tracked?: boolean }) {
    const optimistic = { ...p, ...change, stock: Math.max(0, change.stock ?? p.stock), min: Math.max(0, change.min ?? p.min) }
    replaceProduct(optimistic)
    try { replaceProduct(await api.put<Product>(`/catalog/product/${p.id}/stock`, change)) }
    catch (e) { replaceProduct(p); handleError(e) }
  }

  /** A scanned code: the catalog product carrying it, or a name suggestion from Open Food Facts. */
  async function lookupBarcode(code: string): Promise<BarcodeLookup | undefined> {
    try { return await api.get<BarcodeLookup>(`/barcode/${encodeURIComponent(code)}`) }
    catch (e) { handleError(e) }
  }

  async function toggleStar(p: Product) {
    await saveCatalog({ ...p, starred: !p.starred }, true)
  }

  async function saveCatalog<T extends CatalogDoc>(doc: T, quiet = false): Promise<T | undefined> {
    try {
      const saved = doc.id
        ? await api.put<T>(`/catalog/${doc.kind}/${doc.id}`, doc)
        : await api.post<T>(`/catalog/${doc.kind}`, doc)
      await reloadCatalog()
      if (!quiet) notify(t('settings.saved'))
      return saved
    }
    catch (e) { handleError(e) }
  }

  async function deleteCatalog(doc: CatalogDoc) {
    try {
      await api.del(`/catalog/${doc.kind}/${doc.id}`)
      await reloadCatalog()
      // An archived product is taken off every list by the API: show the current list without it.
      if (doc.kind === 'product') await refreshList()
      notify(t('settings.deleted'))
      return true
    }
    catch (e) { handleError(e); return false }
  }

  async function saveSettings(next: AppSettings) {
    try {
      settings.value = await api.put<AppSettings>('/settings', next)
      applyTheme(settings.value.theme)
      notify(t('settings.saved'))
    }
    catch (e) { handleError(e) }
  }

  async function uploadImage(file: File): Promise<string | undefined> {
    try {
      const { uploadUrl, blobUrl } = await api.post<{ uploadUrl: string; blobUrl: string }>('/images/upload-url', { fileName: file.name, contentType: file.type })
      const res = await fetch(uploadUrl, { method: 'PUT', headers: { 'x-ms-blob-type': 'BlockBlob', 'Content-Type': file.type }, body: file })
      if (!res.ok) throw new Error(`upload_${res.status}`)
      return blobUrl
    }
    catch (e) { handleError(e) }
  }

  /** Copies an Open Food Facts photo into our storage. A failure only means "no photo": saving goes on. */
  async function importImage(url: string): Promise<string | undefined> {
    try { return (await api.post<{ blobUrl: string }>('/images/import', { url })).blobUrl }
    catch { notify(t('scan.photoFailed')); return undefined }
  }

  // ---- lists management ----
  async function createList(listName: string) {
    try {
      const l = await api.post<ShoppingList>('/lists', { name: listName })
      await reloadCatalog()
      await selectList(l.listId)
    }
    catch (e) { handleError(e) }
  }

  async function renameList(l: ShoppingList, listName: string) {
    try { await api.put(`/lists/${l.listId}`, { name: listName }); await reloadCatalog(); await refreshList() }
    catch (e) { handleError(e) }
  }

  /** Saves the current list's walk order (rayon ids); an empty order goes back to the default. */
  async function setAisleOrder(order: string[]) {
    if (!listId.value || !view.value) return false
    if (readOnly.value) { notify(t('lock.readOnly', { name: lockedBy.value })); return false }
    try {
      const list = await api.put<ShoppingList>(`/lists/${listId.value}/aisles`, { order })
      view.value = { ...view.value, list }
      notify(t('settings.saved'))
      return true
    }
    catch (e) { handleError(e); return false }
  }

  async function deleteList(l: ShoppingList) {
    try {
      await api.del(`/lists/${l.listId}`)
      await reloadCatalog()
      if (listId.value === l.listId && lists.value[0]) await selectList(lists.value[0].listId)
    }
    catch (e) { handleError(e) }
  }

  // ---- promos ----
  async function loadPromos() {
    try { promos.value = await api.get<PromoView>(`/promos${listId.value ? `?listId=${listId.value}` : ''}`) }
    catch (e) { handleError(e) }
  }

  async function analysePromos(url: string) {
    promos.value = await api.post<PromoView>('/promos/source', { url })
    await reloadCatalog()
  }

  async function refreshPromos() {
    promos.value = await api.post<PromoView>(`/promos/refresh${listId.value ? `?listId=${listId.value}` : ''}`)
  }

  // ---- feedback ----
  let toastTimer: ReturnType<typeof setTimeout> | null = null
  function notify(message: string) {
    toast.value = message
    if (toastTimer) clearTimeout(toastTimer)
    toastTimer = setTimeout(() => { toast.value = null }, 3500)
  }

  function handleError(e: unknown) {
    if (e instanceof ApiError) {
      const key = `errors.${e.body.error}`
      const name = e.body.details?.lock?.userName ?? ''
      notify(t(key, { name }) !== key ? t(key, { name }) : (e.body.message ?? t('errors.generic')))
    }
    else notify(t('errors.network'))
  }

  return {
    me, settings, catalog, lists, listId, view, promos, loaded, loadError, toast, editing,
    products, productById, categoryById, categories, walkCategories, items, itemByProduct, lock, readOnly, lockedBy, otherMembers,
    name, productName, categoryOfItem,
    load, refreshList, selectList, refreshListCounts, listProgress, startEditing, stopEditing, startWatching, stopTimers,
    setQuantity, increment, decrement, addByName, toggle, menuProduct, menuItem, isMenuItem, addMenu, setNote, addTemplate, restockLow, finishShopping, sendNotice,
    reloadCatalog, setStock, lookupBarcode, toggleStar, saveCatalog, deleteCatalog, saveSettings, uploadImage, importImage,
    createList, renameList, deleteList, setAisleOrder, loadPromos, analysePromos, refreshPromos, notify, handleError,
  }
}

export function categoryLabel(c: Category | undefined, locale: string) {
  return c ? localName(c, locale) : ''
}

const THEME_KEYS: Record<string, string> = {
  accent: '--color-accent', bg: '--color-bg', surface: '--color-surface', text: '--color-text',
}

/** Applies colour overrides from Settings > Apparence. */
export function applyTheme(theme: Record<string, string> | undefined) {
  if (typeof document === 'undefined') return
  const root = document.documentElement
  for (const [key, cssVar] of Object.entries(THEME_KEYS)) {
    const value = theme?.[key]
    if (value) root.style.setProperty(cssVar, value)
    else root.style.removeProperty(cssVar)
  }
}

function safeStorage<T>(fn: () => T): T | null {
  try { return fn() }
  catch { return null }
}

const LANG_KEY = 'panier.lang'
export function deviceLocale(): string | null {
  return safeStorage(() => localStorage.getItem(LANG_KEY))
}
export function saveDeviceLocale(code: string) {
  safeStorage(() => localStorage.setItem(LANG_KEY, code))
}
