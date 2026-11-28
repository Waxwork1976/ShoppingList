<script setup lang="ts">
import { initials, isLow } from '~/utils/logic'

defineProps<{ title?: string; subtitle?: string; wide?: boolean; hideTabs?: boolean }>()

const p = usePanier()
const { t } = useI18n()
const route = useRoute()

const lowCount = computed(() => p.products.value.filter(isLow).length)
const promoCount = computed(() => p.promos.value?.deals.filter(d => d.reasons.length && !d.reasons.includes('known')).length ?? 0)
const tabs = computed(() => [
  { to: '/', label: t('tabs.list'), count: p.items.value.length },
  { to: '/inventaire', label: t('tabs.inventory'), count: lowCount.value, suffix: t('tabs.low') },
  { to: '/promos', label: t('tabs.promos'), count: promoCount.value, suffix: t('tabs.forYou') },
  { to: '/produits', label: t('tabs.products'), count: p.products.value.length, suffix: '' },
])
const isActive = (to: string) => (to === '/' ? route.path === '/' : route.path.startsWith(to))

onMounted(() => {
  if (!p.promos.value && p.settings.value?.promo.storeUrl) void p.loadPromos()
})
</script>

<template>
  <div class="shell" :class="{ wide }">
    <!-- Desktop navigation -->
    <header class="nav desktop">
      <NuxtLink to="/" class="nav-brand">Panier</NuxtLink>
      <NuxtLink v-for="tab in tabs" :key="tab.to" :to="tab.to" class="nav-link" :class="{ on: isActive(tab.to) }">
        {{ tab.label }}<span v-if="tab.count" class="nav-count">{{ tab.count }}</span>
      </NuxtLink>
      <NuxtLink to="/magasin" class="nav-link" :class="{ on: isActive('/magasin') }">{{ t('tabs.store') }}</NuxtLink>
      <NuxtLink to="/reglages" class="nav-link" :class="{ on: isActive('/reglages') }">{{ t('tabs.settings') }}</NuxtLink>
      <span class="muted">{{ p.me.value?.name }}</span>
      <NuxtLink to="/reglages" class="avatar" :aria-label="t('tabs.settings')">{{ initials(p.me.value?.name) }}</NuxtLink>
    </header>

    <!-- Phone header -->
    <slot name="header">
      <header class="phone-head">
        <div class="spread">
          <NuxtLink to="/" class="brand">Panier</NuxtLink>
          <NuxtLink to="/reglages" class="settings-link">
            <span>{{ t('tabs.settings') }}</span>
            <span class="avatar" aria-hidden="true">{{ initials(p.me.value?.name) }}</span>
          </NuxtLink>
        </div>
        <h1 v-if="title" class="title">{{ title }}</h1>
        <div v-if="subtitle" class="muted">{{ subtitle }}</div>
        <slot name="subheader" />
      </header>
    </slot>

    <main class="content">
      <slot />
    </main>

    <slot name="footer" />

    <nav v-if="!hideTabs" class="tabbar" :aria-label="t('tabs.label')">
      <NuxtLink v-for="tab in tabs" :key="tab.to" :to="tab.to" class="tab" :class="{ on: isActive(tab.to) }">
        <span>{{ tab.label }}</span>
        <span class="tab-count">{{ tab.suffix ? `${tab.count} ${tab.suffix}` : tab.count || '' }}</span>
      </NuxtLink>
    </nav>

    <div v-if="p.toast.value" class="toast" role="status">{{ p.toast.value }}</div>
  </div>
</template>

<style scoped>
.shell { min-height: 100dvh; display: flex; flex-direction: column; }
.desktop { display: none; }
.phone-head { padding: 16px 16px 12px; border-bottom: 2px solid var(--color-divider); display: flex; flex-direction: column; gap: 2px; }
.brand { font-family: var(--font-heading); font-weight: 800; font-size: 18px; color: var(--color-text); text-decoration: none; }
.title { font-size: 28px; margin-top: 8px; }
.settings-link { display: flex; align-items: center; gap: 8px; color: var(--color-text); text-decoration: none; font-weight: 700; font-size: 13px; }
.content { flex: 1; padding: 0 16px calc(var(--tabbar-h) + 24px + var(--safe-b)); width: 100%; }
.tabbar {
  position: fixed; left: 0; right: 0; bottom: 0; z-index: 20; display: grid; grid-template-columns: repeat(4, 1fr);
  background: var(--color-bg); border-top: 2px solid var(--color-text); padding-bottom: var(--safe-b);
}
.tab {
  min-height: var(--tabbar-h); display: flex; flex-direction: column; align-items: center; justify-content: center;
  color: var(--color-neutral-600); text-decoration: none; font-weight: 700; font-size: 13px; gap: 2px;
  border-top: 3px solid transparent; margin-top: -2px;
}
.tab.on { color: var(--color-text); border-top-color: var(--color-accent); }
.tab-count { font-size: 11px; font-weight: 600; color: var(--color-neutral-600); }
.tab.on .tab-count { color: var(--color-accent-600); }
.nav-link { color: var(--color-neutral-700); text-decoration: none; font-weight: 700; font-size: 14px; padding: 6px 2px; border-bottom: 3px solid transparent; }
.nav-link.on { color: var(--color-text); border-bottom-color: var(--color-accent); }
.nav-count { margin-left: 6px; font-size: 12px; color: var(--color-accent-600); }

@media (min-width: 900px) {
  .desktop { display: flex; }
  .phone-head { display: none; }
  .tabbar { display: none; }
  .content { padding: 0 28px 40px; max-width: 900px; margin: 0 auto; }
  .shell.wide .content { max-width: none; padding: 0; }
  .toast { bottom: 32px; }
}
</style>
