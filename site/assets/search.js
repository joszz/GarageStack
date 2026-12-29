// The search box of the docs pages. The text of every guide is in docs/search-index.js, which is
// fetched when someone first goes to the box. It is a script rather than JSON because the pages'
// Content Security Policy lets them load scripts of their own and nothing else.
import { MAX_RESULTS, markWords, searchParts, searchWords, snippet } from './search-match.js'

const box = document.querySelector('.docs-search')
const input = box.querySelector('input')
const panel = box.querySelector('.docs-search-panel')
const status = box.querySelector('.docs-search-status')
const list = box.querySelector('ul')

let loading = null

function loadParts() {
  loading ??= import('../docs/search-index.js').then(
    (module) => module.default,
    (error) => {
      // Tried again at the next letter.
      loading = null
      throw error
    },
  )
  return loading
}

function line(className, text, words) {
  const element = document.createElement('span')
  element.className = className
  for (const piece of markWords(text, words)) {
    if (piece.marked) {
      const mark = document.createElement('mark')
      mark.textContent = piece.text
      element.append(mark)
    } else {
      element.append(piece.text)
    }
  }
  return element
}

function result(part, words) {
  const link = document.createElement('a')
  link.href = part.href
  link.append(line('docs-search-title', part.title, words))
  if (part.guide !== part.title) link.append(line('docs-search-guide', part.guide, []))
  if (part.text) link.append(line('docs-search-text', snippet(part.text, words), words))
  const item = document.createElement('li')
  item.append(link)
  return item
}

function show(message, items = []) {
  status.textContent = message
  list.replaceChildren(...items)
  panel.hidden = false
}

function close() {
  panel.hidden = true
}

async function search() {
  const query = input.value
  const words = searchWords(query)
  if (words.length === 0) {
    // Enter goes to the first result, so none may be left of the search before.
    list.replaceChildren()
    close()
    return
  }
  let parts
  try {
    parts = await loadParts()
  } catch {
    show('The search could not be loaded. Check your connection and try again.')
    return
  }
  // Something else was typed while the index was on its way.
  if (input.value !== query) return
  const results = searchParts(parts, query)
  let count = results.length === 1 ? '1 result' : `${results.length} results`
  if (results.length === MAX_RESULTS) count = `The best ${MAX_RESULTS} results`
  show(
    results.length > 0 ? count : 'Nothing found. Try fewer or other words.',
    results.map((part) => result(part, words)),
  )
}

/** Up and down move through the box and its results. */
function move(step) {
  const stops = [input, ...list.querySelectorAll('a')]
  const next = stops[stops.indexOf(document.activeElement) + step]
  next?.focus()
}

input.addEventListener('focus', () => {
  loadParts().catch(() => {})
  if (panel.hidden) search()
})
input.addEventListener('input', search)

box.addEventListener('submit', (event) => {
  event.preventDefault()
  list.querySelector('a')?.click()
})
box.addEventListener('keydown', (event) => {
  if (panel.hidden) return
  if (event.key === 'Escape') {
    event.preventDefault()
    input.focus()
    close()
  } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault()
    move(event.key === 'ArrowDown' ? 1 : -1)
  }
})
box.addEventListener('focusout', (event) => {
  // Nothing takes the focus when the panel itself is pressed, on its scroll bar for one.
  if (event.relatedTarget && !box.contains(event.relatedTarget)) close()
})
document.addEventListener('pointerdown', (event) => {
  if (!box.contains(event.target)) close()
})
// A result on this same page only scrolls, so the panel has to go by itself.
list.addEventListener('click', (event) => {
  if (event.target.closest('a')) close()
})
