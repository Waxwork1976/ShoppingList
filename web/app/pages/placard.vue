<script setup lang="ts">
// "Tour du placard" — design 2b: count one product at a time, then add what is under the minimum.
import { isLow, restockQuantity } from '~/utils/logic'

const p = usePanier()
const { t } = useI18n()
const pos = ref(0)

const tracked = computed(() =>
  [...p.products.value.filter(x => x.tracked)].sort((a, b) =>
    (p.categoryById.value.get(a.categoryId)?.order ?? 0) - (p.categoryById.value.get(b.categoryId)?.order ?? 0)))
const current = computed(() => tracked.value[pos.value])
const done = computed(() => pos.value >= tracked.value.length)
const low = computed(() => tracked.value.filter(isLow))
const factor = computed(() => p.settings.value?.restockFactor ?? 2)

async function pick(n: number) {
  if (!current.value) return
  const x = current.value
  pos.value++
  await p.setStock(x, { stock: n })
}

onMounted(() => p.startEditing())
onBeforeUnmount(() => p.stopEditing())
</script>

<template>
  <AppShell :title="t('cupboard.title')">
    <ListBanners />
    <section v-if="!done && current" class="review">
      <div class="muted small">{{ pos + 1 }} / {{ tracked.length }} · {{ p.name(p.categoryById.value.get(current.categoryId)) }}</div>
      <div class="bar"><span :style="{ width: (100 * pos / tracked.length) + '%' }" /></div>
      <h2 class="name">{{ p.name(current) }}</h2>
      <div class="muted">{{ t('cupboard.howMany', { min: current.min }) }}</div>
      <div class="choices">
        <button v-for="n in [0, 1, 2, 3, 4, 5]" :key="n" class="choice" :class="{ on: current.stock === n || (n === 5 && current.stock > 5) }" @click="pick(n)">
          {{ n === 5 ? '5+' : n }}
        </button>
      </div>
      <div class="spread">
        <button class="btn btn-ghost" :disabled="pos === 0" @click="pos--">← {{ t('cupboard.previous') }}</button>
        <button class="btn btn-ghost" @click="pos++">{{ t('cupboard.skip') }}</button>
      </div>
    </section>

    <section v-else class="review">
      <h2>{{ t('cupboard.done') }}</h2>
      <div class="muted">{{ t('cupboard.lowCount', { n: low.length }, low.length) }}</div>
      <div v-for="x in low" :key="x.id" class="row">
        <div class="row-name">{{ p.name(x) }}</div>
        <span v-if="p.itemByProduct.value.has(x.id)" class="muted small">{{ t('inventory.onList', { n: p.itemByProduct.value.get(x.id)!.quantity }) }}</span>
        <span v-else class="accent">+{{ restockQuantity(x, factor) }}</span>
      </div>
      <button v-if="low.some(x => !p.itemByProduct.value.has(x.id))" class="btn btn-primary btn-block" :disabled="p.readOnly.value" @click="p.restockLow()">
        <span>{{ t('inventory.addAll') }}</span><span>→</span>
      </button>
      <button class="btn btn-block" @click="pos = 0"><span>{{ t('cupboard.restart') }}</span><span>↺</span></button>
    </section>
  </AppShell>
</template>

<style scoped>
.review { display: flex; flex-direction: column; gap: 14px; padding: 20px 0; max-width: 560px; }
.name { font-size: 34px; }
.choices { display: grid; grid-template-columns: repeat(6, 1fr); gap: 6px; }
.choice { min-height: 64px; border: 2px solid var(--color-text); background: transparent; font-family: var(--font-heading); font-weight: 800; font-size: 24px; cursor: pointer; }
.choice.on { background: var(--color-text); color: var(--color-bg); }
.choice:hover { background: var(--color-neutral-200); }
.choice.on:hover { background: var(--color-neutral-700); }
</style>
