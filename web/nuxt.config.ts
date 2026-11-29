// Static single-page app: `nuxt generate` writes plain files to .output/public,
// which the deploy script uploads to the Storage account's $web container.
export default defineNuxtConfig({
  compatibilityDate: '2026-11-01',
  ssr: false,
  devtools: { enabled: false },
  modules: ['@nuxtjs/i18n'],
  css: ['~/assets/css/main.css'],
  app: {
    head: {
      htmlAttrs: { lang: 'fr' },
      title: 'Panier',
      meta: [
        { name: 'viewport', content: 'width=device-width, initial-scale=1, viewport-fit=cover' },
        { name: 'theme-color', content: '#121c22' },
        { name: 'description', content: 'Liste de courses, inventaire et promos du foyer.' },
      ],
      link: [
        { rel: 'icon', type: 'image/svg+xml', href: '/icon.svg' },
        { rel: 'manifest', href: '/manifest.webmanifest' },
      ],
    },
  },
  i18n: {
    // French first. To add a language: add i18n/locales/<code>.json and one entry here.
    defaultLocale: 'fr',
    strategy: 'no_prefix',
    locales: [
      { code: 'fr', language: 'fr-FR', name: 'Français', file: 'fr.json' },
      { code: 'en', language: 'en-GB', name: 'English', file: 'en.json' },
    ],
    // French by default; a person's own choice (Réglages > Apparence) is kept on their device.
    detectBrowserLanguage: false,
  },
  typescript: { strict: true },
  // Prerender one page at a time: in parallel, two writes of index.html could overlap and leave a
  // duplicated tail in it (the app's settings then showed as text on every page). Only a few pages exist.
  nitro: { prerender: { concurrency: 1 } },
})
