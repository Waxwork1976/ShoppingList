<script setup lang="ts">
// "Réglages" — everything configurable: rayons, products (with photos and stock), favourite lists,
// lists, household, promotions page, look and language.
import type { AppSettings, Category, Product, Template } from '~/types'

const p = usePanier()
const auth = useAuth()
const { t, locale, locales, setLocale } = useI18n()

const section = ref<string>('produits')
const sections = computed(() => [
  { id: 'produits', label: t('settings.products') },
  { id: 'rayons', label: t('settings.categories') },
  { id: 'favoris', label: t('settings.templates') },
  { id: 'listes', label: t('settings.lists') },
  { id: 'foyer', label: t('settings.household') },
  { id: 'apparence', label: t('settings.appearance') },
  { id: 'compte', label: t('settings.account') },
])

onMounted(() => {
  const hash = location.hash.replace('#', '')
  if (sections.value.some(s => s.id === hash)) section.value = hash
})

// ---- Products ----
const search = ref('')
const showArchived = ref(false)
const editing = ref<Product | null>(null)
const uploading = ref(false)
const shownProducts = computed(() => {
  const q = search.value.trim().toLowerCase()
  return p.catalog.value.products
    .filter(x => (showArchived.value ? true : !x.archived))
    .filter(x => !q || p.name(x).toLowerCase().includes(q) || x.name.toLowerCase().includes(q))
})
function newProduct(): Product {
  return {
    id: '', kind: 'product', name: '', order: 0, translations: {}, categoryId: p.categories.value[0]?.id ?? '',
    unitId: p.catalog.value.units[0]?.id ?? null, defaultQuantity: 1, starred: false, archived: false, tracked: false, stock: 0, min: 0,
  }
}
function edit(x: Product) { editing.value = JSON.parse(JSON.stringify({ ...x, translations: x.translations ?? {} })) }
async function saveProduct() {
  if (!editing.value) return
  if (await p.saveCatalog({ ...editing.value, archived: false })) editing.value = null
}
async function archiveProduct() {
  if (editing.value?.id && (await p.deleteCatalog(editing.value))) editing.value = null
}
async function onImage(e: Event) {
  const file = (e.target as HTMLInputElement).files?.[0]
  if (!file || !editing.value) return
  uploading.value = true
  const url = await p.uploadImage(file)
  uploading.value = false
  if (url) editing.value.imageUrl = url
}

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
    </div>

    <!-- Products -->
    <section v-if="section === 'produits'" class="stack">
      <div class="spread">
        <input v-model="search" class="input" type="search" :placeholder="t('settings.searchProducts')">
        <button class="btn btn-primary" @click="editing = newProduct()">+ {{ t('common.add') }}</button>
      </div>
      <label class="check"><input v-model="showArchived" type="checkbox"> {{ t('settings.showArchived') }}</label>
      <div v-for="x in shownProducts" :key="x.id" class="row clickable" @click="edit(x)">
        <img v-if="x.imageUrl" :src="x.imageUrl" alt="" class="thumb">
        <div class="row-name">
          {{ p.name(x) }} <span v-if="x.starred" class="accent">★</span>
          <div class="muted small">{{ p.name(p.categoryById.value.get(x.categoryId)) }}<template v-if="x.tracked"> · {{ t('settings.trackedShort', { stock: x.stock, min: x.min }) }}</template><template v-if="x.archived"> · {{ t('settings.archived') }}</template></div>
        </div>
        <span aria-hidden="true">›</span>
      </div>
    </section>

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

    <!-- Product editor -->
    <div v-if="editing" class="dialog-backdrop" @click.self="editing = null">
      <form class="dialog" role="dialog" aria-modal="true" @submit.prevent="saveProduct">
        <h2>{{ editing.id ? t('settings.editProduct') : t('settings.newProduct') }}</h2>
        <div class="field"><label>{{ t('settings.name') }}</label><input v-model="editing.name" class="input" required maxlength="120"></div>
        <div v-for="l in locales.filter(x => x.code !== 'fr')" :key="l.code" class="field">
          <label>{{ t('settings.nameIn', { lang: l.name }) }}</label>
          <input v-model="editing.translations![l.code]" class="input">
        </div>
        <div class="grid-2">
          <div class="field">
            <label>{{ t('settings.category') }}</label>
            <select v-model="editing.categoryId" class="input" required>
              <option v-for="c in p.categories.value" :key="c.id" :value="c.id">{{ p.name(c) }}</option>
            </select>
          </div>
          <div class="field">
            <label>{{ t('settings.unit') }}</label>
            <select v-model="editing.unitId" class="input">
              <option v-for="u in p.catalog.value.units" :key="u.id" :value="u.id">{{ p.name(u) }}</option>
            </select>
          </div>
        </div>
        <div class="field"><label>{{ t('settings.defaultQuantity') }}</label><input v-model.number="editing.defaultQuantity" class="input" type="number" min="0.1" step="any" required></div>
        <label class="check"><input v-model="editing.starred" type="checkbox"> {{ t('settings.starred') }}</label>
        <label class="check"><input v-model="editing.tracked" type="checkbox"> {{ t('settings.tracked') }}</label>
        <div v-if="editing.tracked" class="grid-2">
          <div class="field"><label>{{ t('settings.stock') }}</label><input v-model.number="editing.stock" class="input" type="number" min="0" step="any"></div>
          <div class="field"><label>{{ t('inventory.minimum') }}</label><input v-model.number="editing.min" class="input" type="number" min="0" step="any"></div>
        </div>
        <div class="field">
          <label>{{ t('settings.photo') }}</label>
          <img v-if="editing.imageUrl" :src="editing.imageUrl" alt="" class="photo">
          <input type="file" accept="image/jpeg,image/png,image/webp,image/gif,image/avif" @change="onImage">
          <span v-if="uploading" class="small muted">{{ t('settings.uploading') }}</span>
        </div>
        <div class="grid-2">
          <button v-if="editing.id && !editing.archived" type="button" class="btn btn-danger" @click="archiveProduct">{{ t('settings.archive') }}</button>
          <button v-else type="button" class="btn" @click="editing = null">{{ t('common.cancel') }}</button>
          <button class="btn btn-primary" :disabled="uploading">{{ t('common.save') }}</button>
        </div>
      </form>
    </div>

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
.thumb { width: 40px; height: 40px; object-fit: cover; border: 1px solid var(--color-divider); }
.photo { width: 120px; height: 120px; object-fit: cover; border: 2px solid var(--color-divider); }
.tpl-products { max-height: 40vh; overflow-y: auto; border: 1px solid var(--color-divider); padding: 4px 12px; }
.color { padding: 2px; height: 44px; }
.row .input { flex: 1; }
</style>
