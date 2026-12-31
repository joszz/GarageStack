// Puts the saved theme on the page before the app's script and stylesheet arrive, so a light
// theme never paints dark first. A plain script loaded from index.html's head: it mirrors
// applyTheme in src/utils/theme.ts and the settings store's default (the OS preference), which
// take over once the app runs. Keep the three in step.
;(() => {
  const colors = { dark: '#0f1117', light: '#f0f4f8' }
  const read = (key) => JSON.parse(localStorage.getItem(key) ?? '{}')
  const root = document.documentElement
  let theme = matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark'
  let tokens = {}
  try {
    // "system", or nothing saved yet, follows the OS preference above.
    const saved = read('garagestack-settings-ui').theme
    if (saved === 'dark' || saved === 'light') theme = saved
    else {
      // A colour theme: its colours as the app last applied them.
      const applied = read('garagestack-theme')
      if (applied.id && applied.id === saved && applied.base in colors) {
        theme = applied.base
        tokens = applied.tokens
      }
    }
  } catch {
    // Storage blocked or unreadable: the OS preference decides.
  }
  root.dataset.theme = theme
  for (const [token, value] of Object.entries(tokens)) root.style.setProperty(token, value)
  for (const meta of document.querySelectorAll('meta[name="theme-color"]')) {
    meta.removeAttribute('media')
    meta.content = tokens['--color-bg'] ?? colors[theme]
  }
})()
