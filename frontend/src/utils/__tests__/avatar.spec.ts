import { describe, expect, it } from 'vitest'
import { AVATAR_COLORS, avatarColorFor, initialsOf, resolveAvatarColor } from '../avatar'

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

describe('resolveAvatarColor', () => {
  it('follows the name on automatic, and the chosen colour otherwise', () => {
    expect(resolveAvatarColor('auto', 'Jane Doe')).toBe(avatarColorFor('Jane Doe'))
    expect(resolveAvatarColor('purple', 'Jane Doe')).toBe('purple')
  })
})
