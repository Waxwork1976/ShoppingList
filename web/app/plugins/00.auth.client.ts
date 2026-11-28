// Initialises sign-in before the first route is resolved.
export default defineNuxtPlugin(async () => {
  await useAuth().init()
})
