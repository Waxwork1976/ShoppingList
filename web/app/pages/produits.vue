<script setup lang="ts">
// "Produits": the whole catalog in one place — search, filter by rayon, add, edit, archive and restore.
import type { Product } from '~/types'

const p = usePanier()
const { t } = useI18n()

const search = ref('')
const aisle = ref<string | null>(null) // null = Tous
const archivedView = ref(false)
const editing = ref<Product | null>(null)
const scanning = ref(false)

const pool = computed(() => p.catalog.value.products.filter(x => !!x.archived === archivedView.value))
const archivedCount = computed(() => p.catalog.value.products.filter(x => x.archived).length)
const countByCat = computed(() => {
  const m = new Map<string, number>()
  for (const x of pool.value) m.set(x.categoryId, (m.get(x.categoryId) ?? 0) + 1)
  return m
})
const groups = computed(() => {
  const q = search.value.trim().toLowerCase()
  const shown = pool.value
    .filter(x => !aisle.value || x.categoryId === aisle.value)
    .filter(x => !q || p.name(x).toLowerCase().includes(q) || x.name.toLowerCase().includes(q))
  return p.categories.value
    .map(c => ({ category: c, products: shown.filter(x => x.categoryId === c.id).sort((a, b) => a.order - b.order) }))
    .filter(g => g.products.length)
})
const total = computed(() => groups.value.reduce((n, g) => n + g.products.length, 0))

function unitLabel(x: Product) {
  const u = p.catalog.value.units.find(u => u.id === x.unitId)
  return u ? p.name(u) : ''
}
function newProduct(): Product {
  const order = Math.max(0, ...p.catalog.value.products.map(x => x.order)) + 1
  return {
    id: '', kind: 'product', name: search.value.trim(), order, translations: {},
    categoryId: aisle.value ?? p.categories.value[0]?.id ?? '',
    unitId: p.catalog.value.units[0]?.id ?? null, defaultQuantity: 1, starred: false, archived: false, tracked: true, stock: 0, min: 0,
  }
}
function edit(x: Product) { editing.value = JSON.parse(JSON.stringify({ ...x, translations: x.translations ?? {} })) }
const archive = (x: Product) => p.deleteCatalog(x)
const restore = (x: Product) => p.saveCatalog({ ...x, archived: false })
</script>

<template>
  <AppShell :title="t('products.title')" :subtitle="t('products.count', { n: total }, total)" wide>
   <div class="layout">
    <!-- Rayons (laptop): a list on the left -->
    <aside class="rayons">
      <h6>{{ t('list.rayons') }}</h6>
      <button class="rayon" :class="{ on: !aisle }" @click="aisle = null">
        <span>{{ t('list.all') }}</span><span class="muted small">{{ pool.length }}</span>
      </button>
      <button v-for="c in p.categories.value" :key="c.id" class="rayon" :class="{ on: aisle === c.id }" @click="aisle = c.id">
        <span>{{ p.name(c) }}</span><span class="muted small">{{ countByCat.get(c.id) || 0 }}</span>
      </button>
    </aside>

    <div class="main">
    <h1 class="desk-title">{{ t('products.title') }} <span class="muted small">{{ t('products.count', { n: total }, total) }}</span></h1>
    <div class="toolbar">
      <input v-model="search" class="input" type="search" :placeholder="t('settings.searchProducts')">
      <button class="btn" :aria-label="t('scan.button')" @click="scanning = true">
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M3 7V4h3M18 4h3v3M21 17v3h-3M6 20H3v-3M7 8v8M10 8v8M13 8v8M17 8v8" /></svg>
        <span class="scan-label">{{ t('scan.button') }}</span>
      </button>
      <button class="btn btn-primary" @click="editing = newProduct()">+ {{ t('settings.newProduct') }}</button>
    </div>

    <!-- Rayons (phone): chips that wrap -->
    <div class="chips filters" role="group" :aria-label="t('list.rayons')">
      <button class="chip" :aria-pressed="!aisle" @click="aisle = null">{{ t('list.all') }} · {{ pool.length }}</button>
      <button v-for="c in p.categories.value" :key="c.id" class="chip" :aria-pressed="aisle === c.id" @click="aisle = c.id">
        {{ p.name(c) }} · {{ countByCat.get(c.id) || 0 }}
      </button>
    </div>

    <div class="chips views" role="group">
      <button class="chip" :aria-pressed="!archivedView" @click="archivedView = false">{{ t('products.active') }}</button>
      <button class="chip" :aria-pressed="archivedView" @click="archivedView = true">{{ t('products.archived') }} · {{ archivedCount }}</button>
    </div>

    <div v-if="!groups.length" class="empty">{{ archivedView ? t('products.noneArchived') : t('products.none') }}</div>

    <section v-for="g in groups" :key="g.category.id" class="group">
      <div class="section-head"><h6>{{ p.name(g.category) }}</h6><span class="muted small">{{ g.products.length }}</span></div>
      <div v-for="x in g.products" :key="x.id" class="row">
        <StarButton v-if="!x.archived" :on="!!x.starred" @toggle="p.toggleStar(x)" />
        <img v-if="x.imageUrl" :src="x.imageUrl" alt="" class="thumb">
        <button type="button" class="row-name name-btn" @click="edit(x)">
          <span>{{ p.name(x) }}</span>
          <span class="muted small">
            {{ unitLabel(x) }}<template v-if="x.defaultQuantity !== 1"> · ×{{ x.defaultQuantity }}</template><template v-if="x.tracked"> · {{ t('settings.trackedShort', { stock: x.stock, min: x.min }) }}</template>
          </span>
        </button>
        <button v-if="!x.archived" type="button" class="btn btn-sm" @click="archive(x)">{{ t('settings.archive') }}</button>
        <button v-else type="button" class="btn btn-sm" @click="restore(x)">{{ t('products.restore') }}</button>
      </div>
    </section>
    </div>
   </div>

    <ProductEditor v-model="editing" />
    <ScanToInventory v-model="scanning" purpose="catalog" @edit="edit" />
  </AppShell>
</template>

<style scoped>
.toolbar { display: flex; gap: 8px; padding-top: 12px; }
.toolbar .input { flex: 1; min-width: 0; }
.toolbar .btn { flex: none; }
@media (max-width: 480px) { .scan-label { display: none; } }
.filters, .views { padding-top: 10px; }
.filters { flex-wrap: wrap; overflow: visible; }
.rayons, .desk-title { display: none; }

@media (min-width: 900px) {
  .layout { display: grid; grid-template-columns: 220px minmax(0, 1fr); min-height: calc(100dvh - 60px); }
  .rayons { display: flex; flex-direction: column; gap: 2px; border-right: 2px solid var(--color-divider); padding: 20px 0; }
  .rayons h6 { margin: 0 20px 8px; }
  .rayon {
    display: flex; justify-content: space-between; align-items: center; gap: 8px; min-height: 36px; padding: 0 20px 0 17px;
    border: 0; border-left: 3px solid transparent; background: none; font-size: 14px; cursor: pointer; text-align: left; color: inherit;
  }
  .rayon:hover { background: var(--color-neutral-200); }
  .rayon.on { border-left-color: var(--color-accent); background: var(--color-neutral-200); }
  .main { padding: 20px 28px 40px; }
  .desk-title { display: block; font-size: 32px; }
  .filters { display: none; }
  .toolbar { max-width: 640px; }
}
.views .chip { min-height: 30px; font-size: 12px; }
.group { margin-top: 8px; }
.thumb { width: 36px; height: 36px; object-fit: cover; border: 1px solid var(--color-divider); flex: none; }
.name-btn {
  flex: 1; min-width: 0; display: flex; flex-direction: column; align-items: flex-start; gap: 2px;
  border: 0; background: none; padding: 6px 0; text-align: left; cursor: pointer; color: inherit; font: inherit;
}
.name-btn:hover span:first-child { text-decoration: underline; }
</style>
