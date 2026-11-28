// Keeps every device on the latest deployed version. A single-page app keeps the code it first loaded,
// so a tab left open on a phone would go on running an old version after a deploy.
// Checked when the app comes back to the foreground and before changing page (at most once a minute);
// when a new version exists the page reloads: right away when coming back, or as the next page opens.
import { getAppManifest } from '#app'

const MIN_GAP_MS = 60_000

export default defineNuxtPlugin(() => {
  const config = useRuntimeConfig()
  let lastCheck = 0
  let outdated = false

  async function isOutdated(): Promise<boolean> {
    if (outdated) return true
    if (Date.now() - lastCheck < MIN_GAP_MS) return false
    lastCheck = Date.now()
    try {
      const current = await getAppManifest()
      const res = await fetch(`${config.app.baseURL}${config.app.buildAssetsDir.replace(/^\//, '')}builds/latest.json?${Date.now()}`, { cache: 'no-store' })
      if (!res.ok) return false
      const latest = (await res.json()) as { id?: string }
      outdated = !!latest.id && latest.id !== current.id
    }
    catch { /* offline or no manifest: keep the running version */ }
    return outdated
  }

  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState !== 'visible') return
    void isOutdated().then(o => { if (o) window.location.reload() })
  })

  useRouter().beforeEach(async (to, from) => {
    if (from.matched.length && (await isOutdated())) {
      window.location.assign(to.fullPath)
      return false
    }
  })
})
