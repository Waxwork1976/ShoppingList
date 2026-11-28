<script setup lang="ts">
// Shows who is editing (read-only mode) and the last "Prévenir" message from someone else.
const p = usePanier()
const { t, d } = useI18n()
const dismissed = useState<string | null>('p.noticeDismissed', () => null)

const notice = computed(() => {
  const n = p.view.value?.list.notice
  if (!n || n.from === p.me.value?.name || dismissed.value === n.at) return null
  if (Date.now() - new Date(n.at).getTime() > 1000 * 60 * 60 * 24) return null
  return n
})
</script>

<template>
  <div v-if="p.readOnly.value" class="banner" role="status">
    <span>{{ t('lock.readOnly', { name: p.lockedBy.value }) }}</span>
  </div>
  <div v-if="notice" class="banner" role="status">
    <span>{{ notice.message === 'ready' ? t('notice.ready', { name: notice.from }) : `${notice.from} : ${notice.message}` }}
      · {{ d(new Date(notice.at), { hour: '2-digit', minute: '2-digit' }) }}</span>
    <button class="btn btn-ghost btn-sm" @click="dismissed = notice.at">{{ t('common.ok') }}</button>
  </div>
</template>
