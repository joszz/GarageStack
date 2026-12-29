// Finds the parts of the guides that hold every word of a search. No page in here, only the
// matching, so it can be tested on its own (frontend/scripts/site-guides/search.spec.mjs).

/**
 * One heading of a guide with the text under it, as frontend/scripts/site-guides.mjs writes them to
 * docs/search-index.js, in the order of the guides in the menu.
 *
 * @typedef {{ href: string, guide: string, title: string, text: string }} Part
 */

export const MAX_RESULTS = 10
/** How much text a result shows, and how much of that comes before the word that was found. */
const SNIPPET_LENGTH = 130
const SNIPPET_BEFORE = 40

/** What a word counts for, by the best place it is in. The start of a word counts double. */
const WEIGHTS = { title: 5, guide: 3, text: 1 }
/** What the words count for extra when they stand together, as typed. */
const PHRASE_IN_TITLE = 10
const PHRASE_IN_TEXT = 3

const isWordCharacter = (character) => /[\p{L}\p{N}]/u.test(character)

/** The words of a search, in lower case, each once. */
export function searchWords(query) {
  return [...new Set(query.toLowerCase().split(/\s+/).filter(Boolean))]
}

/** 0 when the word is not in the text, 1 when it is inside another word, 2 when it starts one. */
function found(text, word) {
  let at = text.indexOf(word)
  if (at < 0) return 0
  for (; at >= 0; at = text.indexOf(word, at + 1)) {
    if (at === 0 || !isWordCharacter(text[at - 1])) return 2
  }
  return 1
}

function score(part, words, phrase) {
  const title = part.title.toLowerCase()
  const guide = part.guide.toLowerCase()
  const text = part.text.toLowerCase()
  let total = 0
  for (const word of words) {
    const points = Math.max(
      found(title, word) * WEIGHTS.title,
      found(guide, word) * WEIGHTS.guide,
      found(text, word) * WEIGHTS.text,
    )
    if (points === 0) return 0
    total += points
  }
  if (title.includes(phrase)) return total + PHRASE_IN_TITLE
  return text.includes(phrase) ? total + PHRASE_IN_TEXT : total
}

/**
 * The parts that hold every word, the best first. Equal ones keep the order of the menu, so the
 * guides to using GarageStack come before those to working on it.
 *
 * @param {Part[]} parts
 * @param {string} query
 * @returns {Part[]}
 */
export function searchParts(parts, query) {
  const words = searchWords(query)
  if (words.length === 0) return []
  const phrase = words.join(' ')
  return parts
    .map((part) => ({ part, points: score(part, words, phrase) }))
    .filter(({ points }) => points > 0)
    .sort((a, b) => b.points - a.points)
    .slice(0, MAX_RESULTS)
    .map(({ part }) => part)
}

/** The bit of a text around the first of the words in it, cut between words. */
export function snippet(text, words) {
  const lower = text.toLowerCase()
  const places = words.map((word) => lower.indexOf(word)).filter((at) => at >= 0)
  const first = places.length > 0 ? Math.min(...places) : 0
  let start = Math.max(0, first - SNIPPET_BEFORE)
  if (start > 0) start = Math.min(first, text.indexOf(' ', start) + 1 || first)
  let end = Math.min(text.length, start + SNIPPET_LENGTH)
  const space = text.lastIndexOf(' ', end)
  if (end < text.length && space > first) end = space
  return (start > 0 ? '… ' : '') + text.slice(start, end) + (end < text.length ? ' …' : '')
}

/** The text in pieces, those that are one of the words marked. */
export function markWords(text, words) {
  if (words.length === 0) return [{ text, marked: false }]
  // The longest first, so "charging" is marked whole when "charge" was typed beside it.
  const pattern = [...words]
    .sort((a, b) => b.length - a.length)
    .map((word) => word.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'))
    .join('|')
  return text
    .split(new RegExp(`(${pattern})`, 'giu'))
    .map((piece, index) => ({ text: piece, marked: index % 2 === 1 }))
    .filter((piece) => piece.text !== '')
}
