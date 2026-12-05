/**
 * The account's avatar: its initials in a coloured circle. GarageStack keeps no photo, as it keeps
 * no user record: the name comes from the password login or the identity provider.
 */

/** The colours offered for the avatar, each dark enough for white initials (4.5:1 or more). */
export const AVATAR_COLORS = [
  { id: 'blue', color: '#2563eb' },
  { id: 'teal', color: '#0f766e' },
  { id: 'green', color: '#15803d' },
  { id: 'orange', color: '#c2410c' },
  { id: 'red', color: '#dc2626' },
  { id: 'pink', color: '#be185d' },
  { id: 'purple', color: '#7c3aed' },
] as const

export type AvatarColor = (typeof AVATAR_COLORS)[number]['id']

/** The colour the name gives, unless one is chosen. */
export const AUTO_AVATAR_COLOR = 'auto'

/** The user's own colour, picked with a colour well. */
export const CUSTOM_AVATAR_COLOR = 'custom'

/** The colour chosen in the settings: the name's own, one of the palette, or the user's own. */
export type AvatarColorSetting = typeof AUTO_AVATAR_COLOR | AvatarColor | typeof CUSTOM_AVATAR_COLOR

export const AVATAR_COLOR_SETTINGS: readonly AvatarColorSetting[] = [
  AUTO_AVATAR_COLOR,
  ...AVATAR_COLORS.map((c) => c.id),
  CUSTOM_AVATAR_COLOR,
]

const WORD_SEPARATORS = /[\s._+-]+/u
const LETTER_OR_DIGIT = /^[\p{L}\p{N}]/u

// The first character as a person counts it: a letter outside the basic plane is one, not half.
function firstCharacter(word: string): string {
  return [...word][0] ?? ''
}

/**
 * Up to two initials: of the first and the last word, or of the only one. An email address gives
 * those of the part before the @. Words that start with a symbol or an emoji are passed over, and
 * a name with no letter at all gives none, so the avatar shows the user icon instead.
 */
export function initialsOf(name: string, locale?: string): string {
  const local = name.trim().split('@')[0] ?? ''
  const words = local.split(WORD_SEPARATORS).filter((word) => LETTER_OR_DIGIT.test(word))
  const first = words[0]
  if (!first) return ''
  const last = words.length > 1 ? words[words.length - 1]! : ''
  return (firstCharacter(first) + (last ? firstCharacter(last) : '')).toLocaleUpperCase(locale)
}

/** The palette colour a name gets unless one is chosen: always the same one for the same name. */
export function avatarColorFor(name: string): AvatarColor {
  let hash = 0
  for (const char of name.trim().toLowerCase()) {
    hash = (hash * 31 + char.codePointAt(0)!) >>> 0
  }
  return AVATAR_COLORS[hash % AVATAR_COLORS.length]!.id
}

/** The paint of a palette colour. */
export function avatarPaint(id: AvatarColor): string {
  return AVATAR_COLORS.find((c) => c.id === id)!.color
}

/**
 * The colour the avatar is drawn in: the user's own once picked, a chosen palette colour, or the
 * name's own. Custom chosen before a colour is picked shows the name's own until then.
 */
export function resolveAvatarPaint(
  setting: AvatarColorSetting,
  custom: string | null,
  name: string,
): string {
  if (setting === CUSTOM_AVATAR_COLOR && custom) return custom
  if (setting === AUTO_AVATAR_COLOR || setting === CUSTOM_AVATAR_COLOR) {
    return avatarPaint(avatarColorFor(name))
  }
  return avatarPaint(setting)
}

const DARK_INITIALS = '#111827'
const LIGHT_INITIALS = '#ffffff'

function channel(value: number): number {
  const c = value / 255
  return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
}

function luminance(hex: string): number {
  const n = Number.parseInt(hex.slice(1), 16)
  return (
    0.2126 * channel((n >> 16) & 255) + 0.7152 * channel((n >> 8) & 255) + 0.0722 * channel(n & 255)
  )
}

/**
 * White or near-black initials, whichever stands out more on the colour: a pale colour the user
 * picks would hide white ones.
 */
export function initialsColorOn(hex: string): string {
  const background = luminance(hex)
  const onWhite = 1.05 / (background + 0.05)
  const onDark = (background + 0.05) / (luminance(DARK_INITIALS) + 0.05)
  return onWhite >= onDark ? LIGHT_INITIALS : DARK_INITIALS
}
