import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { CAR_DRAWINGS, carMarkup } from '@/assets/cars'

const mainCss = readFileSync(resolve(process.cwd(), 'src/assets/main.css'), 'utf8')
const diagramCss = readFileSync(resolve(process.cwd(), 'src/assets/carDiagram.css'), 'utf8')

// What the diagram, the map marker and the settings count on from every car they may draw.
describe.each(Object.entries(CAR_DRAWINGS))('the %s car', (_, drawing) => {
  const svg = new DOMParser().parseFromString(
    `<svg xmlns="http://www.w3.org/2000/svg">${carMarkup(drawing, true)}${Object.values(drawing.openings).join('')}</svg>`,
    'image/svg+xml',
  )
  const classes = new Set(
    [...svg.querySelectorAll('[class^=car-svg]')].map((el) => el.classList.item(0)),
  )

  it('is well-formed, with nothing the Content Security Policy blocks', () => {
    expect(svg.querySelector('parsererror')).toBeNull()
    expect(svg.querySelector('[style], style, script')).toBeNull()
  })

  // Several are on one page at once, so an id would be there twice.
  it('has no ids', () => {
    expect(svg.querySelector('[id]')).toBeNull()
  })

  it('takes both paints, and only colours that main.css sets', () => {
    expect(classes).toContain('car-svg-body')
    expect(classes).toContain('car-svg-accent')
    expect([...classes].filter((name) => !mainCss.includes(`.${name} {`))).toStrictEqual([])
    expect(svg.querySelector('[fill], [stroke]')).toBeNull()
  })

  it('fills the box the light beams, cable and badges are laid out around', () => {
    expect(drawing.viewBox.split(' ').slice(2)).toStrictEqual(['108', '208'])
  })

  it('has the glass in its roof only with a sunroof', () => {
    expect(carMarkup(drawing, false)).toBe(drawing.markup)
    expect(carMarkup(drawing, true)).toBe(drawing.markup + drawing.sunroof)
  })

  it('keeps its mirrors apart, so an open door can take its own along', () => {
    const mirrors = svg.querySelectorAll('.car-mirror--left path, .car-mirror--right path')
    expect(mirrors.length).toBeGreaterThanOrEqual(2)
  })

  it('swings every part it opens but its windows, in a way the stylesheet knows', () => {
    const parts = Object.entries(drawing.openings).filter(([id]) => !id.startsWith('window'))
    const swings = parts.flatMap(([, part]) => part.match(/car-panel--\w+/g) ?? [])

    expect(swings).toHaveLength(parts.length)
    expect(swings.filter((swing) => !diagramCss.includes(`.${swing}`))).toStrictEqual([])
  })

  it('lights up the window of each of its doors, on the car and in the door itself', () => {
    const openings = Object.entries(drawing.openings)
    const withArt = (kind: string, art: string) =>
      openings
        .filter(([id, part]) => id.startsWith(kind) && part.includes(art))
        .map(([id]) => id.replace(kind, ''))
    const doors = withArt('door', '')

    expect(doors.length).toBeGreaterThanOrEqual(2)
    expect(new Set(withArt('window', 'class="car-window"'))).toStrictEqual(new Set(doors))
    expect(withArt('door', ' car-door-glass"')).toStrictEqual(doors)
  })

  it('has its axles within the car, the front one ahead', () => {
    expect(drawing.axles.front).toBeGreaterThan(118)
    expect(drawing.axles.rear).toBeGreaterThan(drawing.axles.front)
    expect(drawing.axles.rear).toBeLessThan(362)
  })
})

it('draws a sunroof on every car but the Cyberster, whose roof is down', () => {
  const without = Object.entries(CAR_DRAWINGS).filter(
    ([, { sunroof }]) => !sunroof.includes('<path'),
  )

  expect(without.map(([id]) => id)).toStrictEqual(['cyberster'])
})

it('opens every part of every car, but for what a two-door car with its roof down has not', () => {
  const sides = ['Fl', 'Fr', 'Rl', 'Rr']
  const all = [
    'bonnet',
    'boot',
    ...sides.map((side) => `door${side}`),
    'sunroof',
    ...sides.map((side) => `window${side}`),
  ]
  const missing = Object.entries(CAR_DRAWINGS).map(([id, { openings }]) => [
    id,
    all.filter((part) => !(part in openings)),
  ])

  expect(Object.fromEntries(missing)).toStrictEqual({
    classic: [],
    mg4: [],
    mg5: [],
    hs: [],
    zsEv: [],
    cyberster: ['doorRl', 'doorRr', 'sunroof', 'windowRl', 'windowRr'],
  })
})
