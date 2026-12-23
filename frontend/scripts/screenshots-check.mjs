// Checks that the screenshot gallery is complete, without a browser or a running demo: every shot
// in scripts/screenshots/shots.mjs has its files in documentation/screenshots, no file there is
// left over from a shot that is gone, the gallery's README and the website's screenshots page show
// every one of them (the website with its detail shots folded away in a <details>), no page points at a screenshot that does not exist, and the install
// screenshots in public/ are the same pictures as the gallery's they are copied from.
//
//   pnpm screenshots:check
//
// Part of `pnpm check` and CI, so a shot added without its README entry, or a page that lost one,
// fails the build. Retaking the pictures themselves is `pnpm screenshots` (see the gallery's
// README): this only checks that what is there fits together.
import { readdir, readFile } from 'node:fs/promises'
import { MANIFEST, SHOTS, isDetail, shotFiles } from './screenshots/shots.mjs'

const root = new URL('../../', import.meta.url)
const docs = new URL('documentation/screenshots/', root)
const publicDir = new URL('frontend/public/', root)

/**
 * Pages that show the screenshots, and how a screenshot's path starts on each. `all`: the page
 * shows every shot. `fold`: the detail shots (isDetail) come after this mark, the others before.
 */
const PAGES = [
  { file: 'documentation/screenshots/README.md', prefix: '', all: true },
  { file: 'site/screenshots.html', prefix: 'screenshots/', all: true, fold: '<details' },
  { file: 'site/features.html', prefix: 'screenshots/' },
  { file: 'site/index.html', prefix: 'screenshots/' },
  { file: 'README.md', prefix: 'documentation/screenshots/' },
  ...(await readdir(new URL('documentation/features/', root))).map((name) => ({
    file: `documentation/features/${name}`,
    prefix: '../screenshots/',
  })),
]

const problems = []
const expected = SHOTS.flatMap(shotFiles).map((file) => file.name)
const present = (await readdir(docs)).filter((name) => name.endsWith('.webp'))

for (const name of expected) {
  if (!present.includes(name)) problems.push(`${name} is missing: take it with pnpm screenshots`)
}
for (const name of present) {
  if (!expected.includes(name)) {
    problems.push(`${name} belongs to no shot in scripts/screenshots/shots.mjs: delete it`)
  }
}

for (const page of PAGES) {
  const text = await readFile(new URL(page.file, root), 'utf8')
  const escaped = page.prefix.replace(/[.*+?^${}()|[\]\\/]/g, '\\$&')
  // A screenshot's name is the path's last part, after the page's own prefix.
  const pattern = new RegExp(`(?:^|["'(\\s])${escaped}([\\w-]+\\.webp)`, 'g')
  const names = (part) => new Set([...part.matchAll(pattern)].map((match) => match[1]))
  const shown = names(text)
  for (const name of shown) {
    if (!present.includes(name)) problems.push(`${page.file} shows ${name}, which does not exist`)
  }
  if (!page.all) continue
  for (const name of expected) {
    if (!shown.has(name)) problems.push(`${page.file} does not show ${name}`)
  }
  if (!page.fold) continue
  const fold = text.indexOf(page.fold)
  const folded = fold < 0 ? new Set() : names(text.slice(fold))
  for (const shot of SHOTS) {
    for (const { name } of shotFiles(shot)) {
      if (!shown.has(name) || folded.has(name) === isDetail(shot)) continue
      problems.push(
        isDetail(shot)
          ? `${page.file} shows the detail shot ${name} before its ${page.fold}`
          : `${page.file} folds ${name} away in its ${page.fold}, which is for detail shots`,
      )
    }
  }
}

for (const [shot, name] of Object.entries(MANIFEST)) {
  for (const device of ['desktop', 'mobile']) {
    const install = `screenshot-${device}-${name}.webp`
    const [copy, original] = await Promise.all([
      readFile(new URL(install, publicDir)).catch(() => null),
      readFile(new URL(`${device}-${shot}.webp`, docs)).catch(() => null),
    ])
    if (!copy) problems.push(`frontend/public/${install} is missing`)
    else if (original && !copy.equals(original)) {
      problems.push(`frontend/public/${install} is not the same as ${device}-${shot}.webp`)
    }
  }
}

if (problems.length > 0) {
  console.error(`screenshots: the gallery is out of step\n  ${problems.join('\n  ')}`)
  process.exit(1)
}
console.log(`screenshots: ${expected.length} screenshots, all in place and shown`)
