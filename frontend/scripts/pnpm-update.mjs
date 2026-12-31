// Moves the pinned pnpm to the newest release of the same major that is past the cooldown, in the
// two files that name it: `packageManager` in package.json (what CI and the images install) and
// `pnpmVersion` in the dev container. Prints the new version, or nothing when there is none.
//
//   node scripts/pnpm-update.mjs
//
// Run weekly by .github/workflows/pnpm-update.yml, because Dependabot does not update
// `packageManager`. The lockfile is a separate step there: the new pnpm has to write it.
import { readFile, writeFile } from 'node:fs/promises'
import { newestRelease, replaceOnce } from './pnpm-update/version.mjs'

const packageJson = new URL('../package.json', import.meta.url)
const devContainer = new URL('../../.devcontainer/devcontainer.json', import.meta.url)

const { packageManager } = JSON.parse(await readFile(packageJson, 'utf8'))
const current = /^pnpm@(\d+\.\d+\.\d+)$/.exec(packageManager)?.[1]
if (!current) throw new Error(`Cannot read a pnpm version from packageManager: ${packageManager}`)

const response = await fetch('https://registry.npmjs.org/pnpm')
if (!response.ok) throw new Error(`The npm registry answered ${response.status}`)

const version = newestRelease(await response.json(), current, new Date())
if (version) {
  const changes = [
    [packageJson, /"packageManager": "[^"]*"/, `"packageManager": "pnpm@${version}"`],
    [devContainer, /"pnpmVersion": "[^"]*"/, `"pnpmVersion": "${version}"`],
  ]
  for (const [file, pattern, replacement] of changes) {
    await writeFile(file, replaceOnce(await readFile(file, 'utf8'), pattern, replacement))
  }
  console.log(version)
}
