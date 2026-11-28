<script setup lang="ts">
// "Connexion" (design 1s): Microsoft Entra ID sign-in; accounts outside the household see a refusal.
const auth = useAuth()
const api = useApi()
const { t } = useI18n()
const p = usePanier()
const busy = ref(false)
const checking = ref(false)
const loadError = ref<string | null>(null)
// A sign-in or API failure must be visible, otherwise the page just looks like it reloaded.
const failure = computed(() => auth.error.value ?? loadError.value)

const names = computed(() => (p.settings.value?.household ?? []).map(m => m.name).filter(Boolean))

async function check() {
  if (!auth.account.value || api.denied.value) return
  checking.value = true
  try {
    await p.load(true)
    await navigateTo('/')
  }
  catch (e) {
    console.error('Loading the list after sign-in failed', e)
    if (!api.denied.value) loadError.value = e instanceof Error ? e.message : String(e)
  }
  finally { checking.value = false }
}

async function signIn() {
  busy.value = true
  api.denied.value = false
  auth.error.value = null
  loadError.value = null
  await auth.signIn()
}

async function switchAccount() {
  api.denied.value = false
  await auth.signOut()
}

onMounted(check)
</script>

<template>
  <div class="login">
    <section class="hero">
      <span class="brand">Panier</span>
      <div class="stack">
        <h1 class="slogan">{{ t('login.slogan1') }}<br>{{ t('login.slogan2') }}<br>{{ t('login.slogan3') }}</h1>
        <div class="rule" />
      </div>
    </section>
    <section class="panel">
      <div v-if="api.denied.value" class="msg denied" role="alert">
        {{ t('login.denied', { email: auth.account.value?.username }) }}
      </div>
      <div v-else-if="checking" class="msg">{{ t('login.opening', { name: auth.account.value?.name }) }}</div>
      <div v-else-if="failure" class="msg denied" role="alert">{{ t('login.failed', { error: failure }) }}</div>

      <button v-if="api.denied.value" class="btn btn-secondary btn-block signin" @click="switchAccount">
        <span>{{ t('login.otherAccount') }}</span><span>→</span>
      </button>
      <button v-else class="btn btn-secondary btn-block signin" :disabled="busy || checking" @click="signIn">
        <span class="ms" aria-hidden="true"><span /><span /><span /><span /></span>
        <span>{{ busy ? t('login.redirecting') : t('login.signIn') }}</span>
        <span />
      </button>
      <div class="muted small">{{ names.length ? t('login.hintNames', { names: names.join(', ') }) : t('login.hint') }}</div>
    </section>
  </div>
</template>

<style scoped>
.login { min-height: 100dvh; display: flex; flex-direction: column; max-width: 520px; margin: 0 auto; border-left: 2px solid var(--color-text); border-right: 2px solid var(--color-text); }
.hero { flex: 1; min-height: 380px; background: var(--color-accent); color: var(--color-bg); padding: 24px 20px; display: flex; flex-direction: column; justify-content: space-between; }
.brand { font-family: var(--font-heading); font-weight: 800; font-size: 18px; }
.slogan { font-size: 52px; line-height: .92; letter-spacing: -0.03em; }
.rule { height: 2px; width: 96px; background: var(--color-bg); }
.panel { padding: 24px 20px calc(24px + var(--safe-b)); display: flex; flex-direction: column; gap: 12px; }
.msg { border-top: 2px solid var(--color-text); padding-top: 8px; font-size: 13px; }
.msg.denied { border-top-color: var(--color-accent); color: var(--color-accent-700); }
.signin { min-height: 52px; background: var(--color-surface); color: var(--color-text); border-color: var(--color-text); }
.signin:hover { background: var(--color-neutral-200); }
.ms { display: grid; grid-template-columns: 8px 8px; gap: 2px; }
.ms span { width: 8px; height: 8px; background: var(--color-text); }
</style>
