<script setup lang="ts">
// One tab per list (e.g. one per shop). "list" mode shows item counts and can create a list;
// "store" mode shows what is still to find in each list.
const props = defineProps<{ mode: 'list' | 'store' }>()

const p = usePanier()
const { t } = useI18n()
const adding = ref(false)
const newName = ref('')
const input = ref<HTMLInputElement | null>(null)
const ordering = ref(false)

function count(id: string) {
  const pr = p.listProgress(id)
  if (!pr) return ''
  return String(props.mode === 'store' ? pr.remaining : pr.total)
}

async function openAdd() {
  adding.value = true
  await nextTick()
  input.value?.focus()
}
async function create() {
  const name = newName.value.trim()
  if (!name) return
  await p.createList(name)
  newName.value = ''
  adding.value = false
  void p.refreshListCounts()
}

onMounted(() => { void p.refreshListCounts() })
</script>

<template>
  <div class="switcher">
    <div class="tabs" role="tablist" :aria-label="t('lists.label')">
      <button
        v-for="l in p.lists.value" :key="l.listId" type="button" role="tab" class="tab"
        :aria-selected="l.listId === p.listId.value" @click="p.selectList(l.listId)"
      >
        <span class="tab-name">{{ l.name }}</span>
        <span v-if="count(l.listId)" class="tab-count">{{ count(l.listId) }}</span>
      </button>
      <button v-if="mode === 'list' && !adding" type="button" class="tab add" @click="openAdd">+ {{ t('lists.new') }}</button>
    </div>
    <form v-if="adding" class="add-form" @submit.prevent="create">
      <input ref="input" v-model="newName" class="input" maxlength="60" :placeholder="t('lists.namePlaceholder')" required>
      <button class="btn btn-primary">{{ t('common.add') }}</button>
      <button type="button" class="btn btn-ghost" @click="adding = false">{{ t('common.cancel') }}</button>
    </form>
    <div class="links">
      <button type="button" class="link-btn small" :disabled="!p.view.value" @click="ordering = true">⇅ {{ t('walk.open') }}</button>
      <NuxtLink v-if="mode === 'list' && p.lists.value.length > 1" to="/reglages#listes" class="small muted">{{ t('lists.manage') }}</NuxtLink>
    </div>
    <AisleOrderEditor v-model="ordering" />
  </div>
</template>

<style scoped>
.switcher { display: flex; flex-direction: column; gap: 8px; padding: 12px 0 4px; }
.tabs { display: flex; flex-wrap: wrap; gap: 6px; }
.tab {
  display: inline-flex; align-items: center; gap: 8px; min-height: 40px; padding: 0 14px;
  border: 2px solid var(--color-text); background: var(--color-bg); color: var(--color-text);
  font-weight: 700; font-size: 14px; cursor: pointer;
}
.tab[aria-selected='true'] { background: var(--color-text); color: var(--color-bg); }
.tab-count { font-size: 12px; font-weight: 800; padding: 1px 7px; background: var(--color-accent); color: var(--color-bg); }
.tab.add { border-style: dashed; font-weight: 600; }
.add-form { display: flex; gap: 8px; }
.add-form .input { flex: 1; min-width: 0; }
.links { display: flex; flex-wrap: wrap; gap: 6px 16px; align-items: center; }
.link-btn { border: 0; background: none; padding: 4px 0; font-weight: 700; color: var(--color-text); cursor: pointer; text-decoration: underline; text-underline-offset: 3px; }
.link-btn:disabled { opacity: .5; cursor: default; }
</style>
