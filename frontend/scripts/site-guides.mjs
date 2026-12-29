// Writes the website's docs pages and their search index from the Markdown guides, into docs/ of the folder given. Part of
// site/assemble.sh, which passes the page around a guide on stdin with its partials put in:
//
//   node frontend/scripts/site-guides.mjs _site <guide.html
//
// It lives here rather than in site/ because markdown-it is one of the frontend's packages. What it
// does with a guide is in site-guides/.
import { mkdirSync, readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { text } from 'node:stream/consumers'
import { fileURLToPath } from 'node:url'
import { webpSize } from './screenshots/webpSize.mjs'
import { buildGuides } from './site-guides/guides.mjs'

const root = fileURLToPath(new URL('../../', import.meta.url))
const out = process.argv[2]
if (!out) {
  console.error('site-guides: give the folder of the assembled website')
  process.exit(1)
}

const files = (folder, extension) =>
  readdirSync(join(root, folder))
    .filter((name) => name.endsWith(extension))
    .map((name) => `${folder}/${name}`)

function kind(file) {
  const stats = statSync(join(root, file), { throwIfNoEntry: false })
  if (!stats) return null
  return stats.isDirectory() ? 'folder' : 'file'
}

try {
  const { pages, search } = buildGuides({
    template: await text(process.stdin),
    read: (file) => readFileSync(join(root, file), 'utf8').replaceAll('\r\n', '\n'),
    kind,
    imageSize: (file) => webpSize(readFileSync(join(root, file))),
    guideFiles: [...files('documentation', '.md'), ...files('documentation/features', '.md')],
    sitePages: [...files('site', '.html'), ...files('site/partials', '.html')],
  })
  const docs = resolve(out, 'docs')
  mkdirSync(docs, { recursive: true })
  for (const { name, html } of pages) writeFileSync(join(docs, name), html)
  writeFileSync(join(docs, 'search-index.js'), `export default ${JSON.stringify(search)}\n`)
  console.log(`site-guides: ${pages.length} pages`)
} catch (error) {
  console.error(`site-guides: the docs pages cannot be built\n  ${error.message}`)
  process.exit(1)
}
