<script setup lang="ts">
// Product editor dialog, used by the "Produits" page. Edits a copy; saving or archiving closes it.
import type { Product } from '~/types'

const editing = defineModel<Product | null>({ required: true })
const p = usePanier()
const { t, locales } = useI18n()
const uploading = ref(false)

// Barcodes edited as text: "7610200337983, 96385074".
const barcodeText = computed({
  get: () => (editing.value?.barcodes ?? []).join(', '),
  set: (v: string) => { if (editing.value) editing.value.barcodes = v.split(/[\s,;]+/).map(s => s.trim()).filter(Boolean) },
})

async function save() {
  if (!editing.value) return
  if (await p.saveCatalog({ ...editing.value })) editing.value = null
}
async function archive() {
  if (editing.value?.id && (await p.deleteCatalog(editing.value))) editing.value = null
}
async function restore() {
  if (editing.value && (await p.saveCatalog({ ...editing.value, archived: false }))) editing.value = null
}
async function onImage(e: Event) {
  const file = (e.target as HTMLInputElement).files?.[0]
  if (!file || !editing.value) return
  uploading.value = true
  const url = await p.uploadImage(file)
  uploading.value = false
  if (url && editing.value) editing.value.imageUrl = url
}
</script>

<template>
  <div v-if="editing" class="dialog-backdrop" @click.self="editing = null">
    <form class="dialog" role="dialog" aria-modal="true" @submit.prevent="save">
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
        <label>{{ t('products.barcodes') }}</label>
        <input v-model="barcodeText" class="input" inputmode="numeric" :placeholder="t('products.barcodesHelp')">
      </div>
      <div class="field">
        <label>{{ t('settings.photo') }}</label>
        <img v-if="editing.imageUrl" :src="editing.imageUrl" alt="" class="photo">
        <input type="file" accept="image/jpeg,image/png,image/webp,image/gif,image/avif" @change="onImage">
        <span v-if="uploading" class="small muted">{{ t('settings.uploading') }}</span>
      </div>
      <div class="grid-2">
        <button v-if="editing.id && !editing.archived" type="button" class="btn btn-danger" @click="archive">{{ t('settings.archive') }}</button>
        <button v-else-if="editing.id && editing.archived" type="button" class="btn" @click="restore">{{ t('products.restore') }}</button>
        <button v-else type="button" class="btn" @click="editing = null">{{ t('common.cancel') }}</button>
        <button class="btn btn-primary" :disabled="uploading">{{ t('common.save') }}</button>
      </div>
    </form>
  </div>
</template>

<style scoped>
.photo { width: 120px; height: 120px; object-fit: cover; border: 2px solid var(--color-divider); }
</style>
