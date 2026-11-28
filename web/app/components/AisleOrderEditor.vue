<script setup lang="ts">
// Walk order of the current list's shop: drag the rayons (mouse, finger or pen) or use ↑/↓.
// Pointer events instead of HTML5 drag-and-drop, which does not work with touch.
import type { Category } from '~/types'

const open = defineModel<boolean>({ required: true })
const p = usePanier()
const { t } = useI18n()

const order = ref<Category[]>([])
const rows = ref<HTMLElement[]>([])
const dragging = ref(-1)
const saving = ref(false)

watch(open, v => { if (v) order.value = [...p.walkCategories.value] }, { immediate: true })

function move(from: number, to: number) {
  if (to < 0 || to >= order.value.length || from === to) return
  const next = [...order.value]
  next.splice(to, 0, next.splice(from, 1)[0]!)
  order.value = next
}

function onDown(e: PointerEvent, i: number) {
  dragging.value = i
  ;(e.currentTarget as HTMLElement).setPointerCapture(e.pointerId)
  e.preventDefault()
}
function onMove(e: PointerEvent) {
  if (dragging.value < 0) return
  const target = rows.value.findIndex(el => {
    const r = el?.getBoundingClientRect()
    return r && e.clientY >= r.top && e.clientY <= r.bottom
  })
  if (target >= 0 && target !== dragging.value) {
    move(dragging.value, target)
    dragging.value = target
  }
}
function onUp() { dragging.value = -1 }

async function save() {
  saving.value = true
  const ok = await p.setAisleOrder(order.value.map(c => c.id))
  saving.value = false
  if (ok) open.value = false
}
async function reset() {
  saving.value = true
  const ok = await p.setAisleOrder([])
  saving.value = false
  if (ok) open.value = false
}
</script>

<template>
  <div v-if="open" class="dialog-backdrop" @click.self="open = false">
    <div class="dialog" role="dialog" aria-modal="true">
      <h2>{{ t('walk.title', { list: p.view.value?.list.name ?? '' }) }}</h2>
      <p class="muted small">{{ t('walk.help') }}</p>
      <ol class="aisles" :class="{ dragging: dragging >= 0 }">
        <li
          v-for="(c, i) in order" :key="c.id" :ref="el => { if (el) rows[i] = el as HTMLElement }"
          class="aisle" :class="{ lifted: dragging === i }"
        >
          <span
            class="grip" role="button" :aria-label="t('walk.drag')"
            @pointerdown="onDown($event, i)" @pointermove="onMove" @pointerup="onUp" @pointercancel="onUp"
          >⠿</span>
          <span class="num">{{ i + 1 }}</span>
          <span class="aisle-name">{{ p.name(c) }}</span>
          <button type="button" class="icon-btn" :disabled="i === 0" :aria-label="t('settings.up')" @click="move(i, i - 1)">↑</button>
          <button type="button" class="icon-btn" :disabled="i === order.length - 1" :aria-label="t('settings.down')" @click="move(i, i + 1)">↓</button>
        </li>
      </ol>
      <div class="grid-2">
        <button type="button" class="btn btn-ghost" :disabled="saving || !p.view.value?.list.aisleOrder?.length" @click="reset">{{ t('walk.reset') }}</button>
        <button type="button" class="btn btn-primary" :disabled="saving || p.readOnly.value" @click="save">{{ t('common.save') }}</button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.aisles { list-style: none; margin: 0; padding: 0; max-height: 55vh; overflow-y: auto; border-top: 2px solid var(--color-text); }
.aisles.dragging { user-select: none; }
.aisle { display: flex; align-items: center; gap: 10px; min-height: 48px; border-bottom: 1px solid var(--color-divider); background: var(--color-bg); }
.aisle.lifted { background: var(--color-neutral-200); outline: 2px solid var(--color-accent); position: relative; z-index: 1; }
.grip { touch-action: none; cursor: grab; font-size: 20px; padding: 8px 6px; color: var(--color-neutral-600); }
.dragging .grip { cursor: grabbing; }
.num { width: 22px; font-weight: 800; color: var(--color-neutral-600); font-size: 13px; }
.aisle-name { flex: 1; font-weight: 600; }
</style>
