import { describe, expect, it } from 'vitest'
import {
  AVATAR_COLORS,
  avatarColorFor,
  avatarPaint,
  initialsColorOn,
  initialsOf,
  resolveAvatarPaint,
} from '../avatar'

describe('initialsOf', () => {
  it.each([
    ['Jane Doe', 'JD'],
    ['jane doe', 'JD'],
    ['  Jane   van der Berg  ', 'JB'],
    ['demo', 'D'],
    ['jane.doe@example.com', 'JD'],
    ['jane_doe', 'JD'],
    ['driver@example.com', 'D'],
    ['Émile Zola', 'ÉZ'],
    ['🚗 Jane', 'J'],
    ['user42', 'U'],
    ['42', '4'],
  ])('gives %s the initials %s', (name, initials) => {
    expect(initialsOf(name)).toBe(initials)
  })

  it.each(['', '   ', '🚗', '@example.com', '---'])(
    'gives %j none, so the avatar shows the user icon',
    (name) => {
      expect(initialsOf(name)).toBe('')
    },
  )

  it('upper-cases for the language it is given', () => {
    expect(initialsOf('ismail inan', 'tr')).toBe('İİ')
  })
})

describe('avatarColorFor', () => {
  it('gives one name the same colour every time, whatever its case or spacing', () => {
    expect(avatarColorFor('Jane Doe')).toBe(avatarColorFor(' jane doe '))
  })

  it('spreads names over the colours', () => {
    const names = Array.from({ length: 40 }, (_, i) => `driver-${i}`)
    expect(new Set(names.map(avatarColorFor)).size).toBeGreaterThan(AVATAR_COLORS.length / 2)
  })
})

describe('resolveAvatarPaint', () => {
  const own = avatarPaint(avatarColorFor('Jane Doe'))

  it('follows the name on automatic, and the chosen palette colour otherwise', () => {
    expect(resolveAvatarPaint('auto', null, 'Jane Doe')).toBe(own)
    expect(resolveAvatarPaint('purple', '#ffcc00', 'Jane Doe')).toBe('#7c3aed')
  })

  it("takes the user's own colour once picked, and the name's own until then", () => {
    expect(resolveAvatarPaint('custom', '#ffcc00', 'Jane Doe')).toBe('#ffcc00')
    expect(resolveAvatarPaint('custom', null, 'Jane Doe')).toBe(own)
  })
})

describe('initialsColorOn', () => {
  it('writes white initials on every colour of the palette', () => {
    for (const { color } of AVATAR_COLORS) expect(initialsColorOn(color)).toBe('#ffffff')
  })

  it('writes dark initials on a pale colour the user picks', () => {
    expect(initialsColorOn('#ffcc00')).toBe('#111827')
    expect(initialsColorOn('#f4f5f6')).toBe('#111827')
  })
})
