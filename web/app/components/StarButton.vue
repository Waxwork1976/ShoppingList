<script setup lang="ts">
defineProps<{ on: boolean; size?: number }>()
const emit = defineEmits<{ toggle: [] }>()
const { t } = useI18n()
</script>

<template>
  <button type="button" class="star" :class="{ on }" :aria-pressed="on" :aria-label="t('common.favorite')" @click="emit('toggle')">
    <svg :width="size ?? 16" :height="size ?? 16" viewBox="0 0 24 24" :fill="on ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="2" aria-hidden="true">
      <path d="m12 2 3.1 6.3 6.9 1-5 4.9 1.2 6.8-6.2-3.2-6.2 3.2L7 14.2 2 9.3l6.9-1z" />
    </svg>
  </button>
</template>

<style scoped>
.star { width: 32px; height: 44px; border: 0; background: none; padding: 0; cursor: pointer; display: grid; place-items: center; color: var(--color-neutral-500); flex: none; }
.star.on { color: var(--color-accent); }
</style>
