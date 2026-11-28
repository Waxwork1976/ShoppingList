import {
  BrowserAuthError,
  InteractionRequiredAuthError,
  PublicClientApplication,
  type AccountInfo,
} from '@azure/msal-browser'
import type { ClientConfig } from '~/types'

let pca: PublicClientApplication | null = null
let config: ClientConfig | null = null

/** Loads /config.json (written by the deploy script) once. */
export async function loadClientConfig(): Promise<ClientConfig> {
  if (config) return config
  const res = await fetch('/config.json', { cache: 'no-store' })
  if (!res.ok) throw new Error('config_missing')
  config = (await res.json()) as ClientConfig
  return config
}

export function clientConfig(): ClientConfig {
  if (!config) throw new Error('config_not_loaded')
  return config
}

/** Microsoft Entra ID sign-in (authorization code flow with PKCE) through MSAL.js. */
export function useAuth() {
  const account = useState<AccountInfo | null>('auth.account', () => null)
  const ready = useState<boolean>('auth.ready', () => false)
  const error = useState<string | null>('auth.error', () => null)

  async function init() {
    if (ready.value) return
    try {
      const cfg = await loadClientConfig()
      pca = new PublicClientApplication({
        auth: {
          clientId: cfg.clientId,
          authority: cfg.authority,
          redirectUri: cfg.redirectUri ?? `${location.origin}/`,
          postLogoutRedirectUri: `${location.origin}/connexion`,
          navigateToLoginRequestUrl: false,
        },
        cache: { cacheLocation: 'localStorage' },
      })
      await pca.initialize()
      const result = await pca.handleRedirectPromise()
      const active = result?.account ?? pca.getActiveAccount() ?? pca.getAllAccounts()[0] ?? null
      if (active) pca.setActiveAccount(active)
      account.value = active
    }
    catch (e) {
      console.error('Sign-in initialisation failed', e)
      error.value = e instanceof Error ? e.message : String(e)
    }
    finally {
      ready.value = true
    }
  }

  async function signIn() {
    if (!pca) return
    await pca.loginRedirect({ scopes: clientConfig().scopes, prompt: 'select_account' })
  }

  async function signOut() {
    if (!pca) return
    await pca.logoutRedirect({ account: pca.getActiveAccount() ?? undefined })
  }

  /** An access token for the API; falls back to an interactive redirect when consent or a new sign-in is needed. */
  async function getToken(): Promise<string> {
    if (!pca) throw new Error('auth_not_ready')
    const active = pca.getActiveAccount()
    if (!active) throw new Error('not_signed_in')
    const request = { scopes: clientConfig().scopes, account: active }
    try {
      const r = await pca.acquireTokenSilent(request)
      return r.accessToken
    }
    catch (e) {
      if (e instanceof InteractionRequiredAuthError || e instanceof BrowserAuthError) {
        await pca.acquireTokenRedirect(request)
      }
      throw e
    }
  }

  return { account, ready, error, init, signIn, signOut, getToken }
}
