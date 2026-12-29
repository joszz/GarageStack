// Gives every code block a header with its label and a Copy button. The button is left out
// where the browser offers no clipboard (a page opened over plain HTTP), so it never shows a
// button that does nothing; the label still shows.
const COPIED_FOR_MS = 2000
const SVG = 'http://www.w3.org/2000/svg'
// From this script's own address, since the docs pages are a folder deeper than the others.
const ICONS = new URL('icons.svg', document.currentScript.src).pathname

function icon(name) {
  const svg = document.createElementNS(SVG, 'svg')
  svg.setAttribute('class', 'icon')
  svg.setAttribute('aria-hidden', 'true')
  const use = document.createElementNS(SVG, 'use')
  use.setAttribute('href', `${ICONS}#${name}`)
  svg.append(use)
  return svg
}

function copyButton(code) {
  const button = document.createElement('button')
  button.type = 'button'
  button.className = 'btn btn-ghost btn-small copy-button'
  const label = document.createElement('span')
  label.textContent = 'Copy'
  button.append(icon('copy'), label)

  let timer = 0
  button.addEventListener('click', async () => {
    try {
      await navigator.clipboard.writeText(code.textContent)
      label.textContent = 'Copied'
      button.classList.add('is-copied')
    } catch {
      label.textContent = 'Select and copy by hand'
    }
    clearTimeout(timer)
    timer = setTimeout(() => {
      label.textContent = 'Copy'
      button.classList.remove('is-copied')
    }, COPIED_FOR_MS)
  })
  return button
}

for (const block of document.querySelectorAll('.code-block')) {
  const code = block.querySelector('code')
  if (!code) continue

  const head = document.createElement('div')
  head.className = 'code-head'
  const label = document.createElement('span')
  label.className = 'text-muted'
  label.textContent = block.dataset.label ?? ''
  head.append(label)
  if (navigator.clipboard) head.append(copyButton(code))
  block.prepend(head)
}

// A screenshot that moves (data-animated) shows first as its still, which is small, so the page is
// there at once rather than after the megabytes of the animation. Once the page has loaded, the
// animation is fetched, and it takes the still's place only when all of it is in: it never shows
// half loaded. Those who asked for less motion keep the still.
function animate(still) {
  const animated = new Image()
  animated.src = still.dataset.animated
  animated.decode().then(
    () => {
      still.src = animated.src
    },
    () => {},
  )
}

const moving = document.querySelectorAll('img[data-animated]')
if (moving.length > 0 && matchMedia('(prefers-reduced-motion: no-preference)').matches) {
  window.addEventListener('load', () => moving.forEach(animate), { once: true })
}
