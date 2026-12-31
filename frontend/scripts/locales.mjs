// The texts live in one file per language and feature (src/locales/en/dashboard.json), so two
// branches that add texts to different features do not touch the same file.
//
//   node scripts/locales.mjs index          writes every language's index.ts, after adding a group
//   node scripts/locales.mjs adopt [ref]    carries a branch's changes to the old single files
//                                           (src/locales/en.json) over to the split ones
//   node scripts/locales.mjs join <dir>     writes one file per language into <dir>, for a tool
//                                           that translates whole files
//   node scripts/locales.mjs split <dir>    takes such files back
import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { changesBetween, indexSource, withChanges } from './locales/messages.mjs'

const localesDir = fileURLToPath(new URL('../src/locales', import.meta.url))
const read = (file) => JSON.parse(readFileSync(file, 'utf8'))
const write = (file, value) => writeFileSync(file, JSON.stringify(value, null, 2) + '\n')

const languages = () =>
  readdirSync(localesDir, { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => entry.name)

/** The feature groups a language has a file for. */
const groupsOf = (language) =>
  readdirSync(join(localesDir, language))
    .filter((file) => file.endsWith('.json'))
    .map((file) => file.slice(0, -'.json'.length))
    .sort()

const readLanguage = (language) =>
  Object.fromEntries(
    groupsOf(language).map((group) => [group, read(join(localesDir, language, `${group}.json`))]),
  )

function writeLanguage(language, messages) {
  const dir = join(localesDir, language)
  mkdirSync(dir, { recursive: true })
  for (const [group, texts] of Object.entries(messages)) write(join(dir, `${group}.json`), texts)
  for (const group of groupsOf(language))
    if (!(group in messages)) rmSync(join(dir, `${group}.json`))
  writeIndex(language)
}

function writeIndex(language) {
  writeFileSync(join(localesDir, language, 'index.ts'), indexSource(groupsOf(language)))
}

const git = (...args) => execFileSync('git', args, { cwd: localesDir, encoding: 'utf8' })

/** The last single file both sides had: where this branch and `ref` parted. */
function baseFile(language, ref) {
  const base = git('merge-base', 'HEAD', ref).trim()
  return JSON.parse(git('show', `${base}:./${language}.json`))
}

function adopt(ref) {
  const left = readdirSync(localesDir).filter((file) => file.endsWith('.json'))
  if (left.length === 0) {
    console.log('No single locale files left: nothing to carry over.')
    return
  }
  for (const file of left) {
    const language = file.slice(0, -'.json'.length)
    const changes = changesBetween(baseFile(language, ref), read(join(localesDir, file)))
    if (existsSync(join(localesDir, language)))
      writeLanguage(language, withChanges(readLanguage(language), changes))
    rmSync(join(localesDir, file))
    console.log(`${language}: ${changes.length} text(s) carried over`)
  }
}

const [command, argument] = process.argv.slice(2)
switch (command) {
  case 'index':
    languages().forEach(writeIndex)
    break
  case 'adopt':
    adopt(argument ?? 'MERGE_HEAD')
    break
  case 'join':
    mkdirSync(resolve(argument), { recursive: true })
    for (const language of languages())
      write(join(resolve(argument), `${language}.json`), readLanguage(language))
    break
  case 'split':
    for (const file of readdirSync(resolve(argument)).filter((name) => name.endsWith('.json')))
      writeLanguage(file.slice(0, -'.json'.length), read(join(resolve(argument), file)))
    break
  default:
    console.error('Usage: node scripts/locales.mjs index | adopt [ref] | join <dir> | split <dir>')
    process.exit(1)
}
