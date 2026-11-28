<script setup lang="ts">
import { formatQty } from '~/utils/logic'

withDefaults(defineProps<{ value: number; small?: boolean; disabled?: boolean; minusLabel?: string; plusLabel?: string }>(), {
  minusLabel: '−', plusLabel: '+',
})
const emit = defineEmits<{ dec: []; inc: [] }>()
const { t } = useI18n()
</script>

<template>
  <div class="stepper" :class="{ small }">
    <button type="button" :aria-label="t('common.less')" :disabled="disabled" @click="emit('dec')">−</button>
    <div class="value">{{ formatQty(value) }}</div>
    <button type="button" class="plus" :aria-label="t('common.more')" :disabled="disabled" @click="emit('inc')">+</button>
  </div>
</template>

<style scoped>
.stepper { display: flex; border: 1px solid var(--color-divider); flex: none; }
button { width: 44px; height: 44px; border: 0; background: none; cursor: pointer; font-size: 18px; color: var(--color-text); }
button.plus { color: var(--color-accent); }
button:hover:not(:disabled) { background: var(--color-neutral-300); }
button.plus:hover:not(:disabled) { background: var(--color-accent-100); }
button:disabled { opacity: .4; cursor: not-allowed; }
.value { min-width: 36px; padding: 0 4px; display: grid; place-items: center; font-weight: 800; font-size: 15px; border-left: 1px solid var(--color-divider); border-right: 1px solid var(--color-divider); }
.small button { width: 32px; height: 32px; font-size: 16px; }
.small .value { min-width: 32px; font-size: 14px; }
</style>
