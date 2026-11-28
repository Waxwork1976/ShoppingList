<script setup lang="ts">
// "Liste" — design 1a (Rayons): grouped by rayon with steppers. Phone: favourites strip from 1c.
// Laptop: rayons · list · favourites, plus the shopper's live progress when someone is in the store.
import type { Template } from '~/types'
import { groupByCategory, shopProgress } from '~/utils/logic'

const p = usePanier()
const { t, locale } = useI18n()

// null = "Tous": the list grouped by rayon. A rayon id = every product of that rayon, on the list or not.
const activeCat = useState<string | null>('p.activeCat', () => null)
const draft = ref('')
const input = ref<HTMLInputElement | null>(null)

const activeCategory = computed(() => p.walkCategories.value.find(c => c.id === activeCat.value) ?? null)
const aisleProducts = computed(() => activeCategory.value
  ? p.products.value.filter(x => x.categoryId === activeCategory.value!.id).sort((a, b) => a.order - b.order)
  : [])
const placeholder = computed(() => activeCategory.value ? t('list.addIn', { cat: p.name(activeCategory.value) }) : t('list.addAny'))
const sections = computed(() => groupByCategory(p.items.value, p.walkCategories.value, p.categoryOfItem))
const countByCat = computed(() => {
  const m = new Map<string, number>()
  for (const i of p.items.value) { const c = p.categoryOfItem(i); if (c) m.set(c, (m.get(c) ?? 0) + 1) }
  return m
})
const starredNotOnList = computed(() => p.products.value.filter(x => x.starred && !p.itemByProduct.value.has(x.id)))
const templates = computed(() => p.catalog.value.templates)
const others = computed(() => p.otherMembers.value.map(m => m.name).filter(Boolean))
const progress = computed(() => shopProgress(p.items.value))
const shopperActive = computed(() => p.readOnly.value && progress.value.done + progress.value.missing > 0)
const suggestions = computed(() => (activeCategory.value ? aisleProducts.value : p.products.value).map(x => p.name(x)))

const subtitle = computed(() => {
  const n = t('list.count', { n: p.items.value.length }, p.items.value.length)
  if (p.readOnly.value) return `${n} · ${t('lock.short', { name: p.lockedBy.value })}`
  return others.value.length ? `${n} · ${t('list.sharedWith', { names: others.value.join(', ') })}` : n
})

function templatePreview(tpl: Template) {
  return tpl.lines.slice(0, 4).map(l => p.productName(l.productId)).join(', ')
}

async function add() {
  const text = draft.value.trim()
  if (!text) return
  draft.value = ''
  await p.addByName(text, activeCategory.value?.id)
  input.value?.focus()
}

onMounted(() => p.startEditing())
onBeforeUnmount(() => p.stopEditing())
</script>

<template>
  <AppShell :title="p.view.value?.list.name ?? t('list.title')" :subtitle="subtitle" wide>
    <template #subheader>
      <div class="chips fav-strip" :aria-label="t('list.favorites')">
        <button v-if="!p.menuItem.value" class="chip menu-chip" :disabled="p.readOnly.value" @click="p.addMenu()">+ {{ t('menu.name') }}</button>
        <button v-for="tpl in templates" :key="tpl.id" class="chip" :disabled="p.readOnly.value" @click="p.addTemplate(tpl)">+ {{ tpl.name }}</button>
        <button v-for="f in starredNotOnList" :key="f.id" class="chip" :disabled="p.readOnly.value" @click="p.increment(f.id)">★ {{ p.name(f) }}</button>
      </div>
    </template>

    <div class="layout">
      <!-- Rayons (laptop) -->
      <aside class="rayons">
        <h6>{{ t('list.rayons') }}</h6>
        <button class="rayon" :class="{ on: !activeCategory }" @click="activeCat = null">
          <span>{{ t('list.all') }}</span><span class="muted small">{{ p.items.value.length || '' }}</span>
        </button>
        <button v-for="c in p.walkCategories.value" :key="c.id" class="rayon" :class="{ on: c.id === activeCategory?.id }" @click="activeCat = c.id">
          <span>{{ p.name(c) }}</span><span class="muted small">{{ countByCat.get(c.id) || '' }}</span>
        </button>
      </aside>

      <!-- The list -->
      <section class="list">
        <ListSwitcher mode="list" />
        <div class="list-head">
          <div>
            <h1 class="desk-title">{{ p.view.value?.list.name ?? t('list.title') }}</h1>
            <div class="muted desk-only">{{ subtitle }}</div>
          </div>
          <form class="add desk-only" @submit.prevent="add">
            <input v-model="draft" class="input" list="product-names" :placeholder="placeholder" :disabled="p.readOnly.value">
            <button class="btn btn-primary" :disabled="p.readOnly.value">{{ t('common.add') }}</button>
          </form>
        </div>

        <ListBanners />

        <!-- One rayon: its whole catalog, with the quantity already on the list -->
        <div v-if="activeCategory" class="section">
          <div class="section-head"><h6>{{ p.name(activeCategory) }}</h6><span class="muted small">{{ countByCat.get(activeCategory.id) || 0 }}/{{ aisleProducts.length }}</span></div>
          <div v-if="!aisleProducts.length" class="empty">{{ t('list.emptyAisle') }}</div>
          <div v-for="prod in aisleProducts" :key="prod.id" class="row" :class="{ 'on-list': p.itemByProduct.value.has(prod.id) }">
            <StarButton :on="!!prod.starred" @toggle="p.toggleStar(prod)" />
            <div class="row-name"><span>{{ p.name(prod) }}</span></div>
            <QtyStepper
              :value="p.itemByProduct.value.get(prod.id)?.quantity ?? 0"
              :disabled="p.readOnly.value"
              @dec="p.decrement(prod.id)" @inc="p.increment(prod.id)"
            />
          </div>
        </div>

        <!-- Tous: the list grouped by rayon -->
        <div v-else-if="!sections.length" class="empty">{{ t('list.empty') }}</div>
        <div v-for="s in (activeCategory ? [] : sections)" :key="s.category.id" class="section">
          <div class="section-head"><h6>{{ p.name(s.category) }}</h6><span class="muted small">{{ s.items.length }}</span></div>
          <div v-for="it in s.items" :key="it.id" class="row">
            <StarButton :on="!!p.productById.value.get(it.productId)?.starred" @toggle="p.toggleStar(p.productById.value.get(it.productId)!)" />
            <div class="row-name">
              <span :class="{ strike: it.done || it.missing }">{{ p.productName(it.productId) }}</span>
              <span v-if="it.missing" class="small accent"> · {{ t('store.missing') }}</span>
              <span v-if="p.isMenuItem(it)" class="small muted"> · {{ it.note || t('menu.shopperChooses') }}</span>
            </div>
            <button v-if="p.isMenuItem(it)" type="button" class="icon-btn" :aria-label="t('common.delete')" :disabled="p.readOnly.value" @click="p.setQuantity(it, 0)">×</button>
            <QtyStepper v-else :value="it.quantity" :disabled="p.readOnly.value" @dec="p.setQuantity(it, it.quantity - 1)" @inc="p.setQuantity(it, it.quantity + 1)" />
          </div>
        </div>

        <div class="actions">
          <NuxtLink to="/magasin" class="btn btn-block">{{ t('list.goShopping') }} <span>→</span></NuxtLink>
          <button v-for="name in others" :key="name" class="btn btn-primary btn-block" :disabled="!p.items.value.length" @click="p.sendNotice()">
            <span>{{ t('list.notify', { name }) }}</span><span>→</span>
          </button>
        </div>
      </section>

      <!-- Favourites + live shopper progress (laptop) -->
      <aside class="side">
        <div v-if="shopperActive" class="card live">
          <h6>{{ t('list.live', { name: p.lockedBy.value }) }}</h6>
          <div class="live-count"><strong>{{ progress.done }}/{{ progress.total }}</strong> <span class="muted">{{ t('store.inBasket') }}</span></div>
          <div class="bar"><span :style="{ width: progress.percent + '%' }" /></div>
          <div v-if="progress.missing" class="small">
            {{ t('store.missing') }} : {{ p.items.value.filter(i => i.missing).map(i => p.productName(i.productId)).join(', ') }}
          </div>
        </div>

        <div class="card menu-card">
          <div class="card-title">{{ t('menu.name') }}</div>
          <div class="muted small">{{ p.menuItem.value ? (p.menuItem.value.note || t('menu.shopperChooses')) : t('menu.help') }}</div>
          <button v-if="!p.menuItem.value" class="btn btn-sm" :disabled="p.readOnly.value" @click="p.addMenu()">{{ t('list.addToList') }}</button>
        </div>

        <h6>{{ t('list.templates') }}</h6>
        <div v-for="tpl in templates" :key="tpl.id" class="card">
          <div class="spread"><div class="card-title">{{ tpl.name }}</div><span class="muted small">{{ t('list.products', { n: tpl.lines.length }, tpl.lines.length) }}</span></div>
          <div class="muted small">{{ templatePreview(tpl) }}</div>
          <button class="btn btn-sm" :disabled="p.readOnly.value" @click="p.addTemplate(tpl)">{{ t('list.addToList') }}</button>
        </div>
        <NuxtLink to="/reglages#favoris" class="small">{{ t('list.editTemplates') }}</NuxtLink>

        <h6>{{ t('list.starred') }}</h6>
        <div class="fav-grid">
          <button v-for="f in starredNotOnList" :key="f.id" class="chip" :disabled="p.readOnly.value" @click="p.increment(f.id)">+ {{ p.name(f) }}</button>
        </div>
        <div v-if="!starredNotOnList.length" class="muted small">{{ t('list.allStarredOnList') }}</div>
      </aside>
    </div>

    <template #footer>
      <form class="add-bar" @submit.prevent="add">
        <div class="chips cat-chips">
          <button type="button" class="chip" :aria-pressed="!activeCategory" @click="activeCat = null">{{ t('list.all') }}</button>
          <button v-for="c in p.walkCategories.value" :key="c.id" type="button" class="chip" :aria-pressed="c.id === activeCategory?.id" @click="activeCat = c.id">{{ p.name(c) }}</button>
        </div>
        <div class="add-row">
          <input ref="input" v-model="draft" class="input" list="product-names" :placeholder="placeholder" :disabled="p.readOnly.value" enterkeyhint="done">
          <button class="btn btn-primary add-btn" :aria-label="t('common.add')" :disabled="p.readOnly.value">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" aria-hidden="true"><path d="M12 5v14M5 12h14" /></svg>
          </button>
        </div>
      </form>
      <datalist id="product-names"><option v-for="s in suggestions" :key="s" :value="s" /></datalist>
    </template>
  </AppShell>
</template>

<style scoped>
.fav-strip { margin-top: 10px; }
.menu-chip { border-style: dashed; }
.menu-card { border-style: dashed; }
.layout { display: block; }
.rayons, .side, .desk-only, .desk-title { display: none; }
.list { padding-bottom: 120px; }
.list-head { display: none; }
.actions { display: flex; flex-direction: column; gap: 8px; margin-top: 24px; }
.add-bar {
  position: fixed; left: 0; right: 0; bottom: calc(var(--tabbar-h) + var(--safe-b)); z-index: 15;
  background: var(--color-bg); border-top: 2px solid var(--color-text); padding: 8px 16px 10px; display: flex; flex-direction: column; gap: 8px;
}
.add-row { display: flex; gap: 8px; }
.add-btn { width: 48px; min-height: 48px; padding: 0; }
.add-row .input { min-height: 48px; flex: 1; }
.cat-chips .chip { min-height: 30px; font-size: 12px; }
.row:not(.on-list) .row-name { color: var(--color-neutral-700); }
.row.on-list .row-name { font-weight: 700; }

@media (min-width: 900px) {
  .layout { display: grid; grid-template-columns: 200px minmax(0, 1fr) 300px; min-height: calc(100dvh - 60px); }
  .rayons { display: flex; flex-direction: column; gap: 2px; border-right: 2px solid var(--color-divider); padding: 20px 0; }
  .rayons h6 { margin: 0 20px 8px; }
  .rayon {
    display: flex; justify-content: space-between; align-items: center; min-height: 36px; padding: 0 20px 0 17px;
    border: 0; border-left: 3px solid transparent; background: none; font-size: 14px; cursor: pointer; text-align: left;
  }
  .rayon:hover { background: var(--color-neutral-200); }
  .rayon.on { border-left-color: var(--color-accent); background: var(--color-neutral-200); }
  .list { padding: 20px 28px 40px; }
  .list-head { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; padding-bottom: 12px; border-bottom: 2px solid var(--color-text); margin-bottom: 8px; }
  .desk-title { display: block; font-size: 32px; }
  .desk-only { display: block; }
  form.desk-only { display: flex; gap: 8px; }
  .add .input { width: 240px; min-height: 40px; }
  .section { display: grid; grid-template-columns: 150px minmax(0, 1fr); border-bottom: 2px solid var(--color-divider); padding: 8px 0; }
  .section .section-head { border: 0; padding: 12px 0 0; display: block; }
  .section .section-head span { display: none; }
  .section .row { grid-column: 2; min-height: 44px; border-bottom-color: var(--color-neutral-300); }
  .side { display: flex; flex-direction: column; gap: 12px; border-left: 2px solid var(--color-divider); padding: 20px; }
  .fav-grid { display: flex; flex-wrap: wrap; gap: 6px; }
  .live { border-color: var(--color-accent); }
  .live-count strong { font-family: var(--font-heading); font-size: 28px; }
  .add-bar, .fav-strip { display: none; }
  .actions { flex-direction: row; max-width: 640px; }
}
</style>
