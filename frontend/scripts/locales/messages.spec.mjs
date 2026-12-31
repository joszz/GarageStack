import { describe, expect, it } from 'vitest'
import { changesBetween, indexSource, withChanges } from './messages.mjs'

describe('carrying a branch over to the split locale files', () => {
  const before = { nav: { map: 'Map', trips: 'Trips' }, demo: { hint: 'Sample data' } }

  it('takes the texts added, changed and removed since the branches parted, and nothing else', () => {
    const branch = { nav: { map: 'The map', trips: 'Trips' }, planner: { title: 'Planner' } }
    // What happened on main in the meantime stays.
    const main = { nav: { map: 'Map', trips: 'Journeys' }, demo: { hint: 'Sample data' } }

    expect(withChanges(main, changesBetween(before, branch))).toEqual({
      nav: { map: 'The map', trips: 'Journeys' },
      planner: { title: 'Planner' },
    })
  })

  it('finds nothing to carry over in a file that did not change', () => {
    expect(changesBetween(before, structuredClone(before))).toEqual([])
  })

  it('takes a text that main removed as well', () => {
    const changes = changesBetween(before, { nav: before.nav })

    expect(withChanges({ nav: before.nav }, changes)).toEqual({ nav: before.nav })
  })
})

it('writes an index that imports every group and exports them as one object', () => {
  expect(indexSource(['demo', 'nav'])).toContain(
    "import demo from './demo.json'\nimport nav from './nav.json'\n\nexport default {\n  demo,\n  nav,\n}\n",
  )
})
