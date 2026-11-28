export default defineNuxtRouteMiddleware((to) => {
  const { account } = useAuth()
  const denied = useState<boolean>('auth.denied', () => false)
  if (to.path === '/connexion') return
  if (!account.value || denied.value) return navigateTo('/connexion')
})
