import { describe, expect, it } from 'vitest'
import en from '@/locales/en.json'

// A text that is asked for by a key nobody wrote shows the key itself, and the type check does not
// see it: t() takes any string. The locale files are held to the same keys by their type, so
// English stands for all of them.

const sources = import.meta.glob<string>(['../**/*.{ts,vue}', '!../**/__tests__/**'], {
  query: '?raw',
  import: 'default',
  eager: true,
})

function textAt(path: string): unknown {
  return path
    .split('.')
    .reduce<unknown>(
      (at, part) =>
        typeof at === 'object' && at !== null ? (at as Record<string, unknown>)[part] : undefined,
      en,
    )
}

/** What `pattern` captures in each source file, as "key (file)". */
function asked(pattern: RegExp): { key: string; where: string }[] {
  return Object.entries(sources).flatMap(([file, source]) =>
    [...source.matchAll(pattern)].map((match) => ({
      key: match[1]!,
      where: `${match[1]} (${file.replace('../', '')})`,
    })),
  )
}

describe('translation keys', () => {
  it('has a text for every key the app asks for', () => {
    const keys = asked(/(?<![\w$])t\(\s*'([\w.-]+)'/g)

    // The pattern still finds them, or the test would pass on nothing.
    expect(keys.length).toBeGreaterThan(1000)
    expect(keys.filter(({ key }) => typeof textAt(key) !== 'string').map((k) => k.where)).toEqual(
      [],
    )
  })

  it('has a group of texts for every key with a part filled in', () => {
    // t(`tripLog.purpose.${purpose}`): what comes before the last dot is there to look in.
    const groups = asked(/(?<![\w$])t\(\s*`([\w.-]+)\.[\w-]*\$\{/g)

    expect(groups.length).toBeGreaterThan(20)
    expect(groups.filter(({ key }) => typeof textAt(key) !== 'object').map((k) => k.where)).toEqual(
      [],
    )
  })
})
