<script setup lang="ts">
// "Mode magasin" — design 1c (shopper): big counter, tick into the basket, "Introuvable", "Terminer les courses".
import { formatQty, groupByCategory, shopProgress } from '~/utils/logic'

const p = usePanier()
const { t } = useI18n()
const confirming = ref(false)
const finishing = ref(false)

const sections = computed(() => groupByCategory(p.items.value, p.walkCategories.value, p.categoryOfItem))
const progress = computed(() => shopProgress(p.items.value))

async function finish() {
  finishing.value = true
  const r = await p.finishShopping()
  finishing.value = false
  confirming.value = false
  if (r) p.notify(t('store.finished', { bought: r.bought, stock: r.stockUpdated }))
}

onMounted(() => p.startEditing())
onBeforeUnmount(() => p.stopEditing())
</script>

<template>
  <AppShell hide-tabs>
    <template #header>
      <header class="store-head">
        <div class="spread">
          <NuxtLink to="/" class="brand">← Panier</NuxtLink>
          <span class="mode">{{ t('store.mode', { name: p.me.value?.name }) }}</span>
        </div>
        <div v-if="p.lists.value.length > 1" class="list-name">{{ p.view.value?.list.name }}</div>
        <div class="counter">
          <span class="big">{{ progress.remaining }}</span>
          <span class="label">{{ t('store.toFind1', progress.remaining) }}<br>{{ t('store.toFind2', progress.remaining) }}</span>
        </div>
        <div class="track"><span :style="{ width: progress.percent + '%' }" /></div>
        <div class="small">{{ t('store.summary', { done: progress.done, missing: progress.missing }) }}</div>
      </header>
    </template>

    <div class="store">
      <ListSwitcher mode="store" />
      <ListBanners />
      <div v-if="!sections.length" class="empty">{{ t('store.empty') }}</div>
      <div v-for="s in sections" :key="s.category.id">
        <h6 class="cat">{{ p.name(s.category) }}</h6>
        <div v-for="it in s.items" :key="it.id" class="row store-row">
          <button class="box" :class="{ on: it.done }" :aria-pressed="it.done" :aria-label="t('store.inBasketAction')" :disabled="p.readOnly.value" @click="p.toggle(it, 'done')">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" aria-hidden="true"><path d="M20 6 9 17l-5-5" /></svg>
          </button>
          <div class="row-name">
            <span :class="{ strike: it.done || it.missing }">{{ p.productName(it.productId) }}</span>
            <span v-if="it.missing" class="missing-label">{{ t('store.missing') }}</span>
            <template v-if="p.isMenuItem(it)">
              <span class="muted small">{{ t('menu.yourChoice') }}</span>
              <input
                class="input menu-note" maxlength="200" :value="it.note ?? ''" :placeholder="t('menu.placeholder')"
                :disabled="p.readOnly.value" enterkeyhint="done"
                @change="p.setNote(it, ($event.target as HTMLInputElement).value)"
                @keydown.enter="($event.target as HTMLInputElement).blur()"
              >
            </template>
            <span v-else-if="it.note" class="muted small">{{ it.note }}</span>
          </div>
          <span class="qty" :class="{ strike: it.done || it.missing }">×{{ formatQty(it.quantity) }}</span>
          <button class="icon-btn miss" :class="{ on: it.missing }" :aria-pressed="it.missing" :aria-label="t('store.missing')" :disabled="p.readOnly.value" @click="p.toggle(it, 'missing')">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" aria-hidden="true"><circle cx="12" cy="12" r="9" /><path d="m5.7 5.7 12.6 12.6" /></svg>
          </button>
        </div>
      </div>
    </div>

    <template #footer>
      <div class="finish">
        <button class="btn btn-secondary btn-block" :disabled="p.readOnly.value || !p.items.value.length" @click="confirming = true">
          <span>{{ t('store.finish') }}</span><span>→</span>
        </button>
      </div>

      <div v-if="confirming" class="dialog-backdrop" @click.self="confirming = false">
        <div class="dialog" role="dialog" aria-modal="true">
          <h2>{{ t('store.finishTitle') }}</h2>
          <p>{{ t('store.finishText', { done: progress.done, missing: progress.missing, remaining: progress.remaining }) }}</p>
          <div class="grid-2">
            <button class="btn" @click="confirming = false">{{ t('common.cancel') }}</button>
            <button class="btn btn-primary" :disabled="finishing" @click="finish">{{ t('store.finish') }}</button>
          </div>
        </div>
      </div>
    </template>
  </AppShell>
</template>

<style scoped>
.store-head { background: var(--color-accent); color: var(--color-bg); padding: 16px 16px 20px; display: flex; flex-direction: column; gap: 12px; }
.brand { font-family: var(--font-heading); font-weight: 800; font-size: 18px; color: var(--color-bg); text-decoration: none; }
.mode { font-size: 12px; font-weight: 600; letter-spacing: .08em; text-transform: uppercase; }
.list-name { font-family: var(--font-heading); font-weight: 800; font-size: 22px; }
.counter { display: flex; align-items: flex-end; gap: 12px; }
.big { font-family: var(--font-heading); font-weight: 800; font-size: 88px; line-height: .8; letter-spacing: -0.04em; }
.label { font-size: 15px; line-height: 1.2; padding-bottom: 4px; }
.track { height: 6px; background: var(--color-accent-300); }
.track span { display: block; height: 6px; background: var(--color-text); transition: width .2s; }
.store { padding-bottom: 90px; max-width: 720px; margin: 0 auto; }
.cat { padding: 18px 0 8px; border-bottom: 2px solid var(--color-text); }
.store-row { gap: 12px; min-height: 60px; }
.box { width: 44px; height: 44px; flex: none; border: 2px solid var(--color-text); background: transparent; color: var(--color-bg); cursor: pointer; display: grid; place-items: center; padding: 0; }
.box svg { opacity: 0; }
.box.on { background: var(--color-text); }
.box.on svg { opacity: 1; }
.row-name { display: flex; flex-direction: column; font-size: 16px; }
.row-name { flex: 1; min-width: 0; }
.menu-note { margin-top: 4px; min-height: 38px; font-size: 14px; }
.missing-label { font-size: 12px; font-weight: 600; color: var(--color-accent-700); }
.qty { font-family: var(--font-heading); font-weight: 800; font-size: 22px; }
.miss { width: 36px; color: var(--color-neutral-500); }
.miss.on { color: var(--color-accent); }
.finish { position: fixed; left: 0; right: 0; bottom: 0; padding: 12px 16px calc(12px + var(--safe-b)); border-top: 2px solid var(--color-text); background: var(--color-bg); z-index: 15; }
.finish .btn { min-height: 48px; max-width: 720px; margin: 0 auto; }
@media (min-width: 900px) { .store-head { padding: 20px max(28px, calc(50% - 360px)); } }
</style>
