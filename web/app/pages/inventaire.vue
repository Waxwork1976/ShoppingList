<script setup lang="ts">
// "Inventaire" — design 2a: stock at home, minimum, low items go to the list in one tap.
import type { Product } from '~/types'
import { groupByCategory, isLow, normalize, restockQuantity, stockPercent } from '~/utils/logic'

const p = usePanier()
const { t } = useI18n()

const tracked = computed(() => p.products.value.filter(x => x.tracked))
const low = computed(() => tracked.value.filter(isLow))
const lowNotOnList = computed(() => low.value.filter(x => !p.itemByProduct.value.has(x.id)))

// Search: accent- and case-insensitive, on the shown name and the French name.
const search = ref('')
const scanning = ref(false)
const query = computed(() => normalize(search.value))
const matches = (x: Product) => !query.value || normalize(p.name(x)).includes(query.value) || normalize(x.name).includes(query.value)
const shown = computed(() => tracked.value.filter(matches))
// Products found by the search but not in the inventory can be added from here.
const untrackedFound = computed(() => (query.value ? p.products.value.filter(x => !x.tracked && matches(x)) : []))
const sections = computed(() => groupByCategory(shown.value, p.categories.value, x => x.categoryId))
const factor = computed(() => p.settings.value?.restockFactor ?? 2)
// Products are in the inventory by default; older ones may not be yet.
const untracked = computed(() => p.products.value.filter(x => !x.tracked))
const trackingAll = ref(false)
async function trackAll() {
  trackingAll.value = true
  try { for (const x of untracked.value) await p.setStock(x, { tracked: true }) }
  finally { trackingAll.value = false }
}

function status(x: Product) {
  if (x.stock <= 0) return t('inventory.empty')
  if (isLow(x)) return t('inventory.low', { min: x.min })
  return t('inventory.ok')
}

onMounted(() => p.startEditing())
onBeforeUnmount(() => p.stopEditing())
</script>

<template>
  <AppShell :title="t('inventory.title')">
    <section class="hero">
      <div class="counter">
        <span class="big">{{ low.length }}</span>
        <span class="label">{{ t('inventory.soon1') }}<br>{{ t('inventory.soon2') }}</span>
      </div>
      <button v-if="lowNotOnList.length" class="btn btn-primary btn-block" :disabled="p.readOnly.value" @click="p.restockLow()">
        <span>{{ t('inventory.addAll') }}</span><span>→</span>
      </button>
      <div v-else-if="!low.length" class="muted">{{ t('inventory.allOk') }}</div>
      <NuxtLink to="/placard" class="btn btn-block"><span>{{ t('cupboard.title') }}</span><span>→</span></NuxtLink>
    </section>

    <ListBanners />

    <div v-if="untracked.length" class="card track-all">
      <div>{{ t('inventory.untracked', { n: untracked.length }, untracked.length) }}</div>
      <button class="btn btn-sm" :disabled="trackingAll" @click="trackAll">{{ t('inventory.trackAll') }}</button>
    </div>

    <div v-if="!tracked.length" class="empty">{{ t('inventory.none') }} <NuxtLink to="/produits">{{ t('tabs.products') }}</NuxtLink></div>

    <div class="search">
      <input v-model="search" class="input" type="search" :placeholder="t('inventory.search')" :aria-label="t('inventory.search')" enterkeyhint="search">
      <button v-if="search" type="button" class="btn btn-ghost" @click="search = ''">{{ t('common.cancel') }}</button>
      <button type="button" class="btn btn-primary" @click="scanning = true">
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M3 7V4h3M18 4h3v3M21 17v3h-3M6 20H3v-3M7 8v8M10 8v8M13 8v8M17 8v8" /></svg>
        <span>{{ t('scan.button') }}</span>
      </button>
    </div>
    <ScanToInventory v-model="scanning" />

    <div v-if="query && !shown.length && !untrackedFound.length" class="empty">{{ t('inventory.noMatch') }}</div>

    <div v-for="x in untrackedFound" :key="x.id" class="row untracked-row">
      <div class="row-name">{{ p.name(x) }} <span class="muted small">· {{ t('inventory.notTracked') }}</span></div>
      <button class="btn btn-sm" @click="p.setStock(x, { tracked: true })">{{ t('inventory.track') }}</button>
    </div>

    <div v-for="s in sections" :key="s.category.id">
      <div class="section-head"><h6>{{ p.name(s.category) }}</h6></div>
      <div v-for="x in s.items" :key="x.id" class="inv-row">
        <div class="inv-main">
          <div class="inv-name">{{ p.name(x) }}</div>
          <div class="small" :class="isLow(x) ? 'accent' : 'muted'">{{ status(x) }}</div>
          <div class="bar"><span :style="{ width: stockPercent(x) + '%', background: isLow(x) ? 'var(--color-accent)' : 'var(--color-neutral-600)' }" /></div>
        </div>
        <div class="inv-min">
          <span class="label">{{ t('inventory.minimum') }}</span>
          <QtyStepper small :value="x.min" @dec="p.setStock(x, { min: x.min - 1 })" @inc="p.setStock(x, { min: x.min + 1 })" />
        </div>
        <QtyStepper :value="x.stock" @dec="p.setStock(x, { stock: x.stock - 1 })" @inc="p.setStock(x, { stock: x.stock + 1 })" />
        <div class="inv-action">
          <span v-if="p.itemByProduct.value.has(x.id)" class="small muted">{{ t('inventory.onList', { n: p.itemByProduct.value.get(x.id)!.quantity }) }}</span>
          <button v-else-if="isLow(x)" class="btn btn-sm" :disabled="p.readOnly.value" @click="p.increment(x.id, restockQuantity(x, factor))">
            {{ t('inventory.toList', { n: restockQuantity(x, factor) }) }}
          </button>
        </div>
      </div>
    </div>
  </AppShell>
</template>

<style scoped>
.hero { display: flex; flex-direction: column; gap: 10px; padding: 16px 0; }
.counter { display: flex; align-items: flex-end; gap: 12px; }
.big { font-family: var(--font-heading); font-weight: 800; font-size: 72px; line-height: .8; color: var(--color-accent); }
.label { font-size: 14px; line-height: 1.2; }
.search {
  position: sticky; top: 0; z-index: 5; display: flex; gap: 8px; padding: 10px 0;
  background: var(--color-bg); border-bottom: 2px solid var(--color-divider);
}
.search .input { flex: 1; min-width: 0; min-height: 44px; }
.untracked-row { gap: 12px; }
.track-all { display: flex; justify-content: space-between; align-items: center; gap: 12px; margin-bottom: 8px; }
.inv-row { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 8px 12px; align-items: center; padding: 10px 0; border-bottom: 1px solid var(--color-divider); }
.inv-main { display: flex; flex-direction: column; gap: 4px; }
.inv-name { font-size: 15px; }
.inv-min { display: none; }
.inv-action { grid-column: 1 / -1; display: flex; justify-content: flex-end; }
.inv-action:empty { display: none; }
@media (min-width: 900px) {
  .inv-row { grid-template-columns: minmax(0, 1fr) auto auto 160px; }
  .inv-min { display: flex; align-items: center; gap: 8px; }
  .inv-min .label { font-size: 11px; color: var(--color-neutral-600); text-transform: uppercase; letter-spacing: .06em; }
  .inv-action { grid-column: auto; }
  .inv-action:empty { display: block; }
}
</style>
