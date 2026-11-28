<script setup lang="ts">
// "Promos" — design 3a: paste the store's promotions page once, the AI reads it every morning,
// deals on the list, low stock or favourites rise to the top.
import type { RankedDeal } from '~/types'

const p = usePanier()
const { t, d } = useI18n()

const url = ref('')
const busy = ref(false)
const filter = ref<'all' | 'forYou' | 'onList' | 'lowStock' | 'starred'>('all')
const changing = ref(false)

const source = computed(() => p.promos.value?.source ?? p.settings.value?.promo)
const setup = computed(() => changing.value || !source.value?.storeUrl)
const deals = computed(() => p.promos.value?.deals ?? [])
const forYou = (r: RankedDeal) => r.reasons.some(x => x !== 'known')
const filtered = computed(() => deals.value.filter(r =>
  filter.value === 'all' ? true : filter.value === 'forYou' ? forYou(r) : r.reasons.includes(filter.value)))
const filters = computed(() => [
  { id: 'all' as const, label: t('promos.filters.all', { n: deals.value.length }) },
  { id: 'forYou' as const, label: t('promos.filters.forYou', { n: deals.value.filter(forYou).length }) },
  { id: 'onList' as const, label: t('promos.filters.onList') },
  { id: 'lowStock' as const, label: t('promos.filters.lowStock') },
  { id: 'starred' as const, label: t('promos.filters.starred') },
])
const host = computed(() => { try { return new URL(source.value?.storeUrl ?? '').host } catch { return '' } })
const readAt = computed(() => p.promos.value?.readAt ? d(new Date(p.promos.value.readAt), { weekday: 'short', hour: '2-digit', minute: '2-digit' }) : '')

function why(r: RankedDeal) {
  return r.reasons.filter(x => x !== 'known').map(x => t(`promos.why.${x}`)).join(' · ')
}

async function analyse() {
  busy.value = true
  try {
    await p.analysePromos(url.value.trim())
    changing.value = false
  }
  catch (e) { p.handleError(e) }
  finally { busy.value = false }
}

async function refresh() {
  busy.value = true
  try { await p.refreshPromos() }
  catch (e) { p.handleError(e) }
  finally { busy.value = false }
}

async function addDeal(r: RankedDeal) {
  if (r.deal.productId) await p.increment(r.deal.productId)
  else await p.addByName(r.deal.matchedProduct ?? r.deal.name)
  await p.loadPromos()
}

onMounted(async () => {
  url.value = source.value?.storeUrl ?? ''
  await p.loadPromos()
  await p.startEditing()
})
onBeforeUnmount(() => p.stopEditing())
</script>

<template>
  <AppShell :title="t('promos.title')" :subtitle="source?.storeUrl ? `${source.storeName || host} · ${t('promos.readAt', { at: readAt })}` : t('promos.noStore')">
    <section v-if="setup" class="setup">
      <h2>{{ t('promos.setupTitle') }}</h2>
      <p class="muted">{{ t('promos.setupText') }}</p>
      <form class="stack" @submit.prevent="analyse">
        <div class="field">
          <label for="promo-url">{{ t('promos.page') }}</label>
          <input id="promo-url" v-model="url" class="input" type="url" required placeholder="https://www.monmagasin.fr/promotions" inputmode="url">
        </div>
        <div v-if="busy" class="stack small">
          <span>{{ t('promos.reading') }}</span>
          <div class="bar indeterminate"><span /></div>
        </div>
        <button class="btn btn-primary btn-block" :disabled="busy || !url"><span>{{ t('promos.analyse') }}</span><span>→</span></button>
        <button v-if="changing" type="button" class="btn btn-ghost" @click="changing = false">{{ t('common.cancel') }}</button>
      </form>
    </section>

    <template v-else>
      <div v-if="source?.status === 'error'" class="banner">{{ t('promos.error') }} {{ source.error }}</div>
      <div class="chips filters">
        <button v-for="f in filters" :key="f.id" class="chip" :aria-pressed="filter === f.id" @click="filter = f.id">{{ f.label }}</button>
      </div>
      <div v-if="busy" class="bar indeterminate"><span /></div>

      <div v-if="!filtered.length" class="empty">{{ deals.length ? t('promos.noneFiltered') : t('promos.none') }}</div>
      <div v-for="(r, i) in filtered" :key="i" class="deal">
        <div class="deal-tag">
          <span class="deal-value">{{ r.deal.deal }}</span>
          <span v-if="r.deal.until" class="small muted">→ {{ r.deal.until }}</span>
        </div>
        <div class="deal-main">
          <div>{{ r.deal.name }}</div>
          <div class="small"><strong>{{ r.deal.price }}</strong> <span v-if="r.deal.oldPrice" class="strike">{{ r.deal.oldPrice }}</span></div>
          <div v-if="why(r)" class="small accent">{{ why(r) }}</div>
        </div>
        <span v-if="r.reasons.includes('onList')" class="small muted">{{ t('promos.onList') }}</span>
        <button v-else class="btn btn-sm" :disabled="p.readOnly.value" @click="addDeal(r)">+ {{ t('common.add') }}</button>
      </div>

      <div class="footer-actions">
        <span class="muted small">{{ t('promos.count', { n: deals.length, at: readAt }) }} · {{ t('promos.source') }} {{ host }}</span>
        <div class="spread">
          <button class="btn btn-sm" :disabled="busy" @click="refresh">{{ t('promos.refresh') }}</button>
          <button class="btn btn-ghost btn-sm" @click="changing = true">{{ t('promos.change') }}</button>
        </div>
      </div>
    </template>
  </AppShell>
</template>

<style scoped>
.setup { display: flex; flex-direction: column; gap: 14px; padding: 20px 0; max-width: 560px; }
.filters { padding: 12px 0; }
.deal { display: flex; align-items: center; gap: 12px; min-height: 72px; padding: 10px 0; border-bottom: 1px solid var(--color-divider); }
.deal-tag { width: 72px; flex: none; display: flex; flex-direction: column; gap: 2px; }
.deal-value { font-family: var(--font-heading); font-weight: 800; font-size: 18px; color: var(--color-accent); }
.deal-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.footer-actions { display: flex; flex-direction: column; gap: 10px; padding: 20px 0; }
</style>
