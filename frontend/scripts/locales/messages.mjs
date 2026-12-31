// What scripts/locales.mjs does with the texts themselves, apart from reading and writing files.

const isGroup = (value) => typeof value === 'object' && value !== null && !Array.isArray(value)

/** Every text by its path: { a: { b: 'x' } } becomes { 'a.b': 'x' }, with the path as an array. */
function texts(messages, path = []) {
  return Object.entries(messages).flatMap(([key, value]) =>
    isGroup(value) ? texts(value, [...path, key]) : [{ path: [...path, key], value }],
  )
}

const byPath = (messages) => new Map(texts(messages).map((t) => [JSON.stringify(t.path), t]))

/** The texts `after` has other than `before`: added, changed, or gone (value undefined). */
export function changesBetween(before, after) {
  const old = byPath(before)
  const now = byPath(after)
  const changed = [...now].filter(
    ([path, { value }]) => JSON.stringify(old.get(path)?.value) !== JSON.stringify(value),
  )
  const gone = [...old].filter(([path]) => !now.has(path))
  return [
    ...changed.map(([, text]) => text),
    ...gone.map(([, { path }]) => ({ path, value: undefined })),
  ]
}

/** `messages` with those changes made; a group whose last text went goes with it. */
export function withChanges(messages, changes) {
  const result = structuredClone(messages)
  for (const { path, value } of changes) set(result, path, value)
  return result
}

function set(group, [key, ...rest], value) {
  if (rest.length > 0) {
    if (!isGroup(group[key])) {
      if (value === undefined) return
      group[key] = {}
    }
    set(group[key], rest, value)
    if (Object.keys(group[key]).length === 0) delete group[key]
  } else if (value === undefined) delete group[key]
  else group[key] = value
}

/** A language's index.ts: its groups as one object, so the language stays one download. */
export function indexSource(groups) {
  return [
    '// Written by `node scripts/locales.mjs index`. A language that lacks a group, or a text in',
    '// one, fails the type check against English.',
    ...groups.map((group) => `import ${group} from './${group}.json'`),
    '',
    'export default {',
    ...groups.map((group) => `  ${group},`),
    '}',
    '',
  ].join('\n')
}
