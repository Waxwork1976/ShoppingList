<script setup lang="ts">
// "Réglages" — rayons, favourite lists, lists, household, look and language.
// Products have their own page (/produits).
import type { AppSettings, Category, Template } from '~/types'

const p = usePanier()
const auth = useAuth()
const { t, locale, locales, setLocale } = useI18n()

const section = ref<string>('rayons')
const sections = computed(() => [
  { id: 'rayons', label: t('settings.categories') },
  { id: 'favoris', label: t('settings.templates') },
  { id: 'listes', label: t('settings.lists') },
  { id: 'foyer', label: t('settings.household') },
  { id: 'apparence', label: t('settings.appearance') },
  { id: 'compte', label: t('settings.account') },
])

onMounted(() => {
  const hash = location.hash.replace('#', '')
  if (hash === 'produits') return navigateTo('/produits', { replace: true })
  if (sections.value.some(s => s.id === hash)) section.value = hash
})

// ---- Categories ----
const newCategory = ref('')
async function addCategory() {
  if (!newCategory.value.trim()) return
  const order = Math.max(0, ...p.categories.value.map(c => c.order)) + 1
  await p.saveCatalog({ id: '', kind: 'category', name: newCategory.value.trim(), order, translations: {} } as Category)
  newCategory.value = ''
}
async function moveCategory(c: Category, dir: -1 | 1) {
  const list = p.categories.value
  const i = list.findIndex(x => x.id === c.id)
  const other = list[i + dir]
  if (!other) return
  await p.saveCatalog({ ...c, order: other.order }, true)
  await p.saveCatalog({ ...other, order: c.order }, true)
}
async function renameCategory(c: Category, name: string) {
  if (name.trim() && name !== c.name) await p.saveCatalog({ ...c, name: name.trim() })
}

// ---- Templates (favourite lists) ----
const editingTemplate = ref<Template | null>(null)
function newTemplate(): Template { return { id: '', kind: 'template', name: '', order: p.catalog.value.templates.length, lines: [] } }
function editTemplate(x: Template) { editingTemplate.value = JSON.parse(JSON.stringify(x)) }
function toggleLine(productId: string) {
  const tpl = editingTemplate.value
  if (!tpl) return
  const i = tpl.lines.findIndex(l => l.productId === productId)
  if (i >= 0) tpl.lines.splice(i, 1)
  else tpl.lines.push({ productId, quantity: 1 })
}
async function saveTemplate() {
  if (editingTemplate.value && (await p.saveCatalog(editingTemplate.value))) editingTemplate.value = null
}
async function deleteTemplate() {
  if (editingTemplate.value?.id && (await p.deleteCatalog(editingTemplate.value))) editingTemplate.value = null
}

// ---- Lists ----
const newListName = ref('')

// ---- Household, appearance ----
const draft = ref<AppSettings | null>(null)
watch(() => p.settings.value, s => { draft.value = s ? JSON.parse(JSON.stringify(s)) : null }, { immediate: true })
function addMember() { draft.value?.household.push({ email: '', name: '', role: 'both' }) }
async function saveSettings() { if (draft.value) await p.saveSettings(draft.value) }
const themeFields = ['accent', 'bg', 'surface', 'text'] as const
async function changeLanguage(code: string) {
  saveDeviceLocale(code)
  await setLocale(code as 'fr' | 'en')
}
</script>

<template>
  <AppShell :title="t('settings.title')">
    <div class="chips tabs">
      <button v-for="s in sections" :key="s.id" class="chip" :aria-pressed="section === s.id" @click="section = s.id">{{ s.label }}</button>
      <NuxtLink to="/produits" class="chip">{{ t('settings.products') }} →</NuxtLink>
    </div>

    <!-- Categories -->
    <section v-if="section === 'rayons'" class="stack">
      <p class="muted">{{ t('settings.categoriesHelp') }}</p>
      <div v-for="(c, i) in p.categories.value" :key="c.id" class="row">
        <input class="input" :value="c.name" :aria-label="t('settings.name')" @change="renameCategory(c, ($event.target as HTMLInputElement).value)">
        <button class="icon-btn" :disabled="i === 0" :aria-label="t('settings.up')" @click="moveCategory(c, -1)">↑</button>
        <button class="icon-btn" :disabled="i === p.categories.value.length - 1" :aria-label="t('settings.down')" @click="moveCategory(c, 1)">↓</button>
        <button class="icon-btn" :aria-label="t('common.delete')" @click="p.deleteCatalog(c)">×</button>
      </div>
      <form class="spread" @submit.prevent="addCategory">
        <input v-model="newCategory" class="input" :placeholder="t('settings.newCategory')">
        <button class="btn btn-primary">{{ t('common.add') }}</button>
      </form>
    </section>

    <!-- Favourite lists -->
    <section v-if="section === 'favoris'" class="stack">
      <div v-for="x in p.catalog.value.templates" :key="x.id" class="row clickable" @click="editTemplate(x)">
        <div class="row-name">{{ x.name }}<div class="muted small">{{ x.lines.map(l => p.productName(l.productId)).join(', ') }}</div></div>
        <span aria-hidden="true">›</span>
      </div>
      <button class="btn btn-primary" @click="editingTemplate = newTemplate()">+ {{ t('settings.newTemplate') }}</button>
    </section>

    <!-- Lists -->
    <section v-if="section === 'listes'" class="stack">
      <div v-for="l in p.lists.value" :key="l.listId" class="row">
        <input class="input" :value="l.name" :aria-label="t('settings.name')" @change="p.renameList(l, ($event.target as HTMLInputElement).value)">
        <button class="btn btn-sm" :disabled="p.listId.value === l.listId" @click="p.selectList(l.listId)">
          {{ p.listId.value === l.listId ? t('settings.current') : t('settings.open') }}
        </button>
        <button class="icon-btn" :disabled="p.lists.value.length < 2" :aria-label="t('common.delete')" @click="p.deleteList(l)">×</button>
      </div>
      <form class="spread" @submit.prevent="p.createList(newListName).then(() => (newListName = ''))">
        <input v-model="newListName" class="input" :placeholder="t('settings.newList')" required>
        <button class="btn btn-primary">{{ t('common.add') }}</button>
      </form>
    </section>

    <!-- Household -->
    <section v-if="section === 'foyer' && draft" class="stack">
      <p class="muted">{{ t('settings.householdHelp') }}</p>
      <div v-for="(m, i) in draft.household" :key="i" class="card">
        <div class="field"><label>{{ t('settings.name') }}</label><input v-model="m.name" class="input"></div>
        <div class="field"><label>{{ t('settings.email') }}</label><input v-model="m.email" class="input" type="email"></div>
        <div class="field">
          <label>{{ t('settings.role') }}</label>
          <select v-model="m.role" class="input">
            <option value="both">{{ t('settings.roles.both') }}</option>
            <option value="prepare">{{ t('settings.roles.prepare') }}</option>
            <option value="shop">{{ t('settings.roles.shop') }}</option>
          </select>
        </div>
        <button class="btn btn-danger btn-sm" @click="draft.household.splice(i, 1)">{{ t('common.delete') }}</button>
      </div>
      <button class="btn" @click="addMember">+ {{ t('settings.addMember') }}</button>
      <div class="field">
        <label>{{ t('settings.restockFactor') }}</label>
        <input v-model.number="draft.restockFactor" class="input" type="number" min="1" max="10" step="0.5">
      </div>
      <button class="btn btn-primary" @click="saveSettings">{{ t('common.save') }}</button>
    </section>

    <!-- Appearance -->
    <section v-if="section === 'apparence' && draft" class="stack">
      <div class="field">
        <label>{{ t('settings.language') }}</label>
        <select class="input" :value="locale" @change="changeLanguage(($event.target as HTMLSelectElement).value)">
          <option v-for="l in locales" :key="l.code" :value="l.code">{{ l.name }}</option>
        </select>
      </div>
      <div class="field">
        <label>{{ t('settings.householdLanguage') }}</label>
        <select v-model="draft.locale" class="input">
          <option v-for="l in locales" :key="l.code" :value="l.code">{{ l.name }}</option>
        </select>
      </div>
      <div class="grid-2">
        <div v-for="k in themeFields" :key="k" class="field">
          <label>{{ t(`settings.colors.${k}`) }}</label>
          <input v-model="draft.theme[k]" class="input color" type="color">
        </div>
      </div>
      <div class="spread">
        <button class="btn btn-ghost" @click="draft.theme = {}">{{ t('settings.resetColors') }}</button>
        <button class="btn btn-primary" @click="saveSettings">{{ t('common.save') }}</button>
      </div>
    </section>

    <!-- Account -->
    <section v-if="section === 'compte'" class="stack">
      <div class="card">
        <div class="card-title">{{ p.me.value?.name }}</div>
        <div class="muted">{{ p.me.value?.email }}</div>
      </div>
      <button class="btn" @click="auth.signOut()">{{ t('settings.signOut') }}</button>
    </section>

    <!-- Favourite list editor -->
    <div v-if="editingTemplate" class="dialog-backdrop" @click.self="editingTemplate = null">
      <form class="dialog" role="dialog" aria-modal="true" @submit.prevent="saveTemplate">
        <h2>{{ editingTemplate.id ? editingTemplate.name : t('settings.newTemplate') }}</h2>
        <div class="field"><label>{{ t('settings.name') }}</label><input v-model="editingTemplate.name" class="input" required></div>
        <div class="label">{{ t('settings.templateProducts', { n: editingTemplate.lines.length }) }}</div>
        <div class="tpl-products">
          <label v-for="x in p.products.value" :key="x.id" class="check">
            <input type="checkbox" :checked="editingTemplate.lines.some(l => l.productId === x.id)" @change="toggleLine(x.id)"> {{ p.name(x) }}
          </label>
        </div>
        <div class="grid-2">
          <button v-if="editingTemplate.id" type="button" class="btn btn-danger" @click="deleteTemplate">{{ t('common.delete') }}</button>
          <button v-else type="button" class="btn" @click="editingTemplate = null">{{ t('common.cancel') }}</button>
          <button class="btn btn-primary">{{ t('common.save') }}</button>
        </div>
      </form>
    </div>
  </AppShell>
</template>

<style scoped>
.tabs { padding: 12px 0; }
.clickable { cursor: pointer; }
.clickable:hover { background: var(--color-neutral-100); }
.tpl-products { max-height: 40vh; overflow-y: auto; border: 1px solid var(--color-divider); padding: 4px 12px; }
.color { padding: 2px; height: 44px; }
.row .input { flex: 1; }
</style>
