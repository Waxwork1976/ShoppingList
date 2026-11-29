<script setup lang="ts">
// Scan a product, from Inventaire (adds to the stock) or Produits (catalog only):
// - known barcode: +1 in stock (and the product joins the inventory if it was not in it);
// - unknown barcode: create the product (name suggested by Open Food Facts) or attach the code to an existing one.
//   A product already in the catalog under another name (e.g. "Bière blonde") is spotted and suggested, and its
//   name and photo can then be updated from the scan.
import type { BarcodeLookup, Product } from '~/types'
import { likelyDuplicates } from '~/utils/logic'

// "inventory" (Inventaire): a scan adds to the stock. "catalog" (Produits): a scan finds, creates or completes a product
// without touching the stock, and a known product can be opened in the editor.
const props = withDefaults(defineProps<{ purpose?: 'inventory' | 'catalog' }>(), { purpose: 'inventory' })
const emit = defineEmits<{ edit: [product: Product] }>()
const open = defineModel<boolean>({ required: true })
const forStock = computed(() => props.purpose === 'inventory')
const p = usePanier()
const { t } = useI18n()

const step = ref<'scan' | 'looking' | 'known' | 'new'>('scan')
const lookup = ref<BarcodeLookup | null>(null)
const productId = ref<string | null>(null)
const added = ref(0)
const saving = ref(false)

// "new" form
const mode = ref<'create' | 'attach'>('create')
const name = ref('')
const categoryId = ref('')
const stock = ref(1)
const attachTo = ref('')
const keepPhoto = ref(true)
const replaceName = ref(false)
const newName = ref('')
const suggestion = computed(() => lookup.value?.suggestion ?? null)
const photoUrl = computed(() => suggestion.value?.imageUrl ?? null)
const target = computed(() => (mode.value === 'attach' ? p.productById.value.get(attachTo.value) : undefined))

// Products that are probably the scanned one (from the scan's name, generic name, brand and categories, or the typed name).
const duplicates = computed(() => likelyDuplicates(p.products.value, [
  suggestion.value?.name, suggestion.value?.genericName, suggestion.value?.brand, suggestion.value?.categories, name.value,
]))

// Attaching to an existing product: its photo is replaced only if asked; a product without photo gets it by default.
// Reset the choices only when another product (or mode) is picked, not when the catalog reloads.
watch([mode, attachTo], () => {
  keepPhoto.value = !target.value?.imageUrl
  replaceName.value = false
  newName.value = suggestion.value?.name ?? ''
})

function useExisting(x: Product) {
  mode.value = 'attach'
  attachTo.value = x.id
}

async function photoToSave(): Promise<string | undefined> {
  return keepPhoto.value && photoUrl.value ? await p.importImage(photoUrl.value) : undefined
}

const product = computed(() => (productId.value ? p.productById.value.get(productId.value) : undefined))
const choices = computed(() => [...p.products.value].sort((a, b) => p.name(a).localeCompare(p.name(b))))

watch(open, v => { if (v) reset() })
function reset() {
  step.value = 'scan'
  lookup.value = null
  productId.value = null
  added.value = 0
}

async function onDetected(code: string) {
  step.value = 'looking'
  const r = await p.lookupBarcode(code)
  if (!r) { step.value = 'scan'; return }
  lookup.value = r
  if (r.product) {
    productId.value = r.product.id
    if (forStock.value) {
      const current = p.productById.value.get(r.product.id) ?? r.product
      await p.setStock(current, { tracked: true, stock: current.stock + 1 })
      added.value = 1
    }
    step.value = 'known'
    return
  }
  mode.value = 'create'
  name.value = r.suggestion?.name ?? ''
  categoryId.value = p.walkCategories.value[0]?.id ?? p.categories.value[0]?.id ?? ''
  stock.value = forStock.value ? 1 : 0
  attachTo.value = ''
  keepPhoto.value = true
  replaceName.value = false
  newName.value = r.suggestion?.name ?? ''
  step.value = 'new'
  // Probably already in the catalog: suggest that product rather than a duplicate.
  const first = duplicates.value[0]
  if (first) useExisting(first)
}

async function adjust(by: number) {
  const x = product.value
  if (!x || x.stock + by < 0) return
  await p.setStock(x, { stock: x.stock + by })
  added.value += by
}

async function saveNew() {
  const code = lookup.value?.code
  if (!code) return
  saving.value = true
  const imageUrl = await photoToSave()
  let saved: Product | undefined
  if (mode.value === 'create') {
    const order = Math.max(0, ...p.catalog.value.products.map(x => x.order)) + 1
    saved = await p.saveCatalog<Product>({
      id: '', kind: 'product', name: name.value.trim(), order, translations: {}, categoryId: categoryId.value,
      unitId: p.catalog.value.units[0]?.id ?? null, defaultQuantity: 1, starred: false, archived: false,
      tracked: true, stock: Math.max(0, stock.value), min: 0, barcodes: [code], imageUrl: imageUrl ?? null,
    })
  }
  else {
    const x = target.value
    if (x) {
      saved = await p.saveCatalog<Product>({
        ...x, barcodes: [...(x.barcodes ?? []), code],
        ...(forStock.value ? { tracked: true, stock: x.stock + Math.max(0, stock.value) } : {}),
        name: replaceName.value && newName.value.trim() ? newName.value.trim() : x.name,
        imageUrl: imageUrl ?? x.imageUrl ?? null,
      })
    }
  }
  saving.value = false
  if (saved) {
    productId.value = saved.id
    added.value = forStock.value ? Math.max(0, stock.value) : 0
    step.value = 'known'
  }
}
</script>

<template>
  <div v-if="open" class="dialog-backdrop" @click.self="open = false">
    <div class="dialog" role="dialog" aria-modal="true">
      <div class="spread">
        <h2>{{ t('scan.title') }}</h2>
        <button type="button" class="icon-btn" :aria-label="t('common.close')" @click="open = false">×</button>
      </div>

      <BarcodeScanner v-if="step === 'scan'" @detected="onDetected" />

      <div v-else-if="step === 'looking'" class="muted">{{ t('scan.looking') }}</div>

      <!-- Known product: its stock went up -->
      <template v-else-if="step === 'known' && product">
        <div class="card found">
          <img v-if="product.imageUrl" :src="product.imageUrl" alt="" class="found-photo">
          <div class="card-title">{{ p.name(product) }}</div>
          <div class="muted small">{{ p.name(p.categoryById.value.get(product.categoryId)) }} · {{ t('scan.code', { code: lookup?.code }) }}</div>
          <div v-if="forStock" class="spread stock">
            <span>{{ t('settings.stock') }}<template v-if="added"> <strong class="accent">(+{{ added }})</strong></template></span>
            <QtyStepper :value="product.stock" @dec="adjust(-1)" @inc="adjust(1)" />
          </div>
          <button v-else type="button" class="btn btn-sm" @click="emit('edit', product); open = false">{{ t('settings.editProduct') }}</button>
        </div>
        <div class="grid-2">
          <button type="button" class="btn" @click="open = false">{{ t('scan.done') }}</button>
          <button type="button" class="btn btn-primary" @click="reset">{{ t('scan.next') }}</button>
        </div>
      </template>

      <!-- Unknown barcode: create the product or attach the code to an existing one -->
      <form v-else-if="step === 'new'" class="stack" @submit.prevent="saveNew">
        <div class="muted small">
          {{ t('scan.code', { code: lookup?.code }) }} ·
          <template v-if="lookup?.suggestion">{{ t('scan.foundOn', { source: lookup.suggestion.source }) }}<template v-if="lookup.suggestion.brand"> · {{ lookup.suggestion.brand }}</template></template>
          <template v-else>{{ t('scan.unknown') }}</template>
        </div>
        <div v-if="duplicates.length" class="card dup" role="status">
          <div class="small">{{ t('scan.maybeDuplicate') }}</div>
          <div class="dup-list">
            <button
              v-for="x in duplicates" :key="x.id" type="button" class="chip"
              :aria-pressed="mode === 'attach' && attachTo === x.id" @click="useExisting(x)"
            >{{ p.name(x) }}</button>
          </div>
        </div>
        <div class="chips">
          <button type="button" class="chip" :aria-pressed="mode === 'create'" @click="mode = 'create'">{{ t('scan.create') }}</button>
          <button type="button" class="chip" :aria-pressed="mode === 'attach'" @click="mode = 'attach'">{{ t('scan.attach') }}</button>
        </div>
        <template v-if="mode === 'create'">
          <div class="field"><label>{{ t('settings.name') }}</label><input v-model="name" class="input" required maxlength="120"></div>
          <div class="field">
            <label>{{ t('settings.category') }}</label>
            <select v-model="categoryId" class="input" required>
              <option v-for="c in p.walkCategories.value" :key="c.id" :value="c.id">{{ p.name(c) }}</option>
            </select>
          </div>
        </template>
        <div v-else class="field">
          <label>{{ t('scan.attachTo') }}</label>
          <select v-model="attachTo" class="input" required>
            <option value="" disabled>{{ t('scan.choose') }}</option>
            <option v-for="x in choices" :key="x.id" :value="x.id">{{ p.name(x) }}</option>
          </select>
        </div>

        <!-- Update the existing product from the scan -->
        <template v-if="target && suggestion">
          <label v-if="suggestion.name && suggestion.name !== target.name" class="check">
            <input v-model="replaceName" type="checkbox">
            <span>{{ t('scan.replaceName', { from: target.name }) }}</span>
          </label>
          <input v-if="replaceName" v-model="newName" class="input" maxlength="120" :aria-label="t('settings.name')">
        </template>

        <label v-if="photoUrl" class="check photo-choice">
          <input v-model="keepPhoto" type="checkbox">
          <img v-if="target?.imageUrl" :src="target.imageUrl" alt="" class="photo old">
          <span v-if="target?.imageUrl" aria-hidden="true">→</span>
          <img :src="photoUrl" alt="" class="photo" referrerpolicy="no-referrer">
          <span>{{ target?.imageUrl ? t('scan.replacePhoto') : t('scan.keepPhoto') }}</span>
        </label>
        <div v-if="forStock" class="field"><label>{{ t('scan.quantity') }}</label><input v-model.number="stock" class="input" type="number" min="0" step="1" required></div>
        <div class="grid-2">
          <button type="button" class="btn" @click="reset">{{ t('scan.rescan') }}</button>
          <button class="btn btn-primary" :disabled="saving">{{ t('common.save') }}</button>
        </div>
      </form>
    </div>
  </div>
</template>

<style scoped>
.found { display: flex; flex-direction: column; gap: 6px; }
.stock { align-items: center; margin-top: 6px; }
.photo-choice { display: flex; align-items: center; gap: 10px; }
.photo { width: 64px; height: 64px; object-fit: contain; background: #fff; border: 1px solid var(--color-divider); }
.photo.old { opacity: .7; }
.dup { display: flex; flex-direction: column; gap: 6px; border-color: var(--color-accent); }
.dup-list { display: flex; flex-wrap: wrap; gap: 6px; }
.found-photo { width: 72px; height: 72px; object-fit: contain; background: #fff; border: 1px solid var(--color-divider); }
</style>
