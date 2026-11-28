<script setup lang="ts">
// In app.vue, useRoute() is not kept in sync with navigation; use the router's current route.
const route = useRouter().currentRoute
const auth = useAuth()
const p = usePanier()
const { t, setLocale, locale, locales } = useI18n()

const needsData = computed(() => route.value.path !== '/connexion' && !!auth.account.value)
const loading = ref(false)

async function boot() {
  if (!needsData.value || p.loaded.value) return
  loading.value = true
  try {
    await p.load()
    // The person's own choice on this device, else the household language.
    const wanted = deviceLocale() ?? p.settings.value?.locale
    if (wanted && wanted !== locale.value && locales.value.some(l => l.code === wanted)) await setLocale(wanted as 'fr' | 'en')
  }
  catch {
    if (useState<boolean>('auth.denied').value) await navigateTo('/connexion')
  }
  finally { loading.value = false }
}

watch(() => route.value.path, boot, { immediate: true })
</script>

<template>
  <div>
    <div v-if="auth.error.value === 'config_missing'" class="boot">
      <h2>{{ t('boot.configTitle') }}</h2>
      <p class="muted">{{ t('boot.configText') }}</p>
    </div>
    <div v-else-if="needsData && !p.loaded.value" class="boot">
      <div class="brand">Panier</div>
      <template v-if="p.loadError.value && !loading">
        <p>{{ t('boot.error') }}</p>
        <button class="btn btn-primary" @click="boot">{{ t('common.retry') }}</button>
      </template>
      <div v-else class="bar indeterminate" style="width: 160px"><span /></div>
    </div>
    <NuxtPage v-else />
  </div>
</template>

<style scoped>
.boot { min-height: 100dvh; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 16px; padding: 24px; text-align: center; }
.brand { font-family: var(--font-heading); font-weight: 800; font-size: 32px; }
</style>
