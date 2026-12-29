// Opens the screenshots full size in PhotoSwipe (photoswipe.com). Each element with
// data-gallery is a gallery of its own: its screenshot links are the slides, in page order. Every
// slide has its own link (#shot-desktop-dashboard), which opens it straight away, and the phone's
// back button closes the viewer instead of leaving the page. Without JavaScript the links still
// open the picture on its own.
//
// PhotoSwipe is a frontend package so Dependabot keeps it current; site/assemble.sh copies it to
// assets/vendor/photoswipe/. The viewer's code is fetched the first time a screenshot is opened.
import PhotoSwipeLightbox from './vendor/photoswipe/photoswipe-lightbox.esm.min.js'

const HASH = '#shot-'
const COPIED_FOR_MS = 2000
// The docs pages are a folder deeper than the others: ../screenshots/.
const SLIDES = 'a[href^="screenshots/"], a[href^="../screenshots/"]'
const ICONS = new URL('icons.svg', import.meta.url).pathname

function icon(name, extra = '') {
  return `<svg class="pswp-icon ${extra}" aria-hidden="true"><use href="${ICONS}#${name}" /></svg>`
}

/** The screenshot's name, its file name without the extension: desktop-dashboard. */
function shotName(link) {
  return link
    .getAttribute('href')
    .replace(/^(\.\.\/)?screenshots\//, '')
    .replace(/\.webp$/, '')
}

/** The short title above the description: the gallery's caption, or the feature's or guide's heading. */
function shotTitle(link) {
  const caption = link.closest('figure')?.querySelector('figcaption')
  const heading = link.closest('.feature-row')?.querySelector('h2')
  const guide = link.closest('.prose')?.querySelector('h1')
  return (caption ?? heading ?? guide)?.textContent.trim() ?? ''
}

function shotLink(name) {
  return new URL(HASH + name, location.href).href
}

const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)').matches

const lightbox = new PhotoSwipeLightbox({
  gallery: '[data-gallery]',
  children: SLIDES,
  pswpModule: () => import('./vendor/photoswipe/photoswipe.esm.min.js'),

  // Grow out of the picture that was clicked, unless the visitor asked for less motion.
  showHideAnimationType: reducedMotion ? 'none' : 'zoom',
  zoomAnimationDuration: reducedMotion ? 0 : 333,
  bgOpacity: 0.97,
  // Room for the buttons above the picture and the caption below it.
  paddingFn: (viewport) =>
    viewport.x < 768
      ? { top: 56, bottom: 104, left: 0, right: 0 }
      : { top: 64, bottom: 112, left: 80, right: 80 },

  indexIndicatorSep: ' of ',
  closeTitle: 'Close (Esc)',
  zoomTitle: 'Zoom in or out (Z)',
  arrowPrevTitle: 'Previous screenshot',
  arrowNextTitle: 'Next screenshot',
  errorMsg: 'This screenshot could not be loaded.',
  closeSVG: icon('xmark'),
  zoomSVG: icon('magnifying-glass-plus', 'zoom-in') + icon('magnifying-glass-minus', 'zoom-out'),
  arrowPrevSVG: icon('chevron-left'),
  arrowNextSVG: icon('chevron-right'),
})

// The size comes from the thumbnail's own width and height, so the markup says it once.
lightbox.addFilter('domItemData', (data, element, link) => {
  const img = link.querySelector('img')
  return {
    ...data,
    width: Number(img?.getAttribute('width')),
    height: Number(img?.getAttribute('height')),
    name: shotName(link),
    title: shotTitle(link),
  }
})

lightbox.on('uiRegister', () => {
  const { pswp } = lightbox

  pswp.ui.registerElement({
    name: 'caption',
    appendTo: 'root',
    className: 'pswp-caption pswp__hide-on-close',
    onInit: (element) => {
      element.setAttribute('aria-live', 'polite')
      const title = document.createElement('p')
      title.className = 'pswp-caption-title'
      const text = document.createElement('p')
      text.className = 'pswp-caption-text'
      element.append(title, text)
      pswp.on('change', () => {
        title.textContent = pswp.currSlide.data.title
        text.textContent = pswp.currSlide.data.alt ?? ''
      })
    },
  })

  // Only where the browser offers a clipboard (not over plain HTTP), as with the code blocks.
  if (!navigator.clipboard) return
  pswp.ui.registerElement({
    name: 'copyLink',
    title: 'Copy a link to this screenshot',
    order: 9,
    isButton: true,
    html: icon('link', 'copy-link') + icon('check', 'copied'),
    onInit: (button) => {
      let timer = 0
      const reset = () => {
        button.classList.remove('is-copied')
        button.title = 'Copy a link to this screenshot'
      }
      pswp.on('change', () => {
        clearTimeout(timer)
        reset()
      })
      button.addEventListener('click', async () => {
        try {
          await navigator.clipboard.writeText(shotLink(pswp.currSlide.data.name))
          button.classList.add('is-copied')
          button.title = 'Link copied'
        } catch {
          button.title = 'The link could not be copied'
        }
        clearTimeout(timer)
        timer = setTimeout(reset, COPIED_FOR_MS)
      })
    },
  })
})

// ── The address bar follows the open screenshot ─────────────────────────────────────────────
// Opening adds a history entry, so the back button closes the viewer. While it is open the
// browser leaves the scrolling alone, so going back does not undo the scroll to the thumbnail.

/**
 * The open viewer's place in the history: 'pushed' on an entry of its own, 'linked' when it was
 * opened from its own link and shares that entry, null while it is closed.
 */
let entry = null
/** Closed with its own button: the history.back() that takes its entry away is on its way. */
let leaving = false

lightbox.on('afterInit', () => {
  const name = lightbox.pswp.currSlide.data.name
  history.scrollRestoration = 'manual'
  if (location.hash === HASH + name) {
    entry = 'linked'
  } else {
    history.pushState({ shot: name }, '', HASH + name)
    entry = 'pushed'
  }
})

// PhotoSwipe reports the first slide before afterInit, which pushes the entry this one replaces.
lightbox.on('change', () => {
  if (entry) history.replaceState(history.state, '', HASH + lightbox.pswp.currSlide.data.name)
})

lightbox.on('close', () => {
  // Bring the picture's thumbnail into view, so the viewer shrinks back into it.
  lightbox.pswp.currSlide?.data.element?.scrollIntoView({ block: 'nearest', behavior: 'instant' })
  if (entry === 'pushed') {
    leaving = true
    history.back()
  } else {
    if (entry === 'linked') history.replaceState(null, '', location.pathname + location.search)
    history.scrollRestoration = 'auto'
  }
  entry = null
})

addEventListener('popstate', () => {
  if (leaving) {
    leaving = false
    history.scrollRestoration = 'auto'
  } else if (entry) {
    // The back button: the viewer's entry is gone already, so closing only closes.
    entry = null
    lightbox.pswp?.close()
  }
})

lightbox.init()

/** Opens the screenshot the address names, for a link someone shared. */
function openFromHash() {
  if (!location.hash.startsWith(HASH) || lightbox.pswp) return
  const name = decodeURIComponent(location.hash.slice(HASH.length))
  for (const gallery of document.querySelectorAll('[data-gallery]')) {
    const slides = [...gallery.querySelectorAll(SLIDES)]
    const index = slides.findIndex((link) => shotName(link) === name)
    if (index < 0) continue
    const fold = slides[index].closest('details')
    if (fold) fold.open = true
    slides[index].scrollIntoView({ block: 'center', behavior: 'instant' })
    lightbox.loadAndOpen(index, { gallery })
    return
  }
}

openFromHash()
addEventListener('hashchange', openFromHash)
