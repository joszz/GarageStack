/**
 * The account's avatar: its initials in a coloured circle. GarageStack keeps no photo, as it keeps
 * no user record: the name comes from the password login or the identity provider.
 */

/** The colours an avatar can take, each a `user-avatar--<id>` class in shell.css. */
export const AVATAR_COLORS = [
  'blue',
  'teal',
  'green',
  'amber',
  'orange',
  'red',
  'pink',
  'purple',
] as const

export type AvatarColor = (typeof AVATAR_COLORS)[number]

/** The colour chosen in the settings, or "auto" for the one the name gives. */
export type AvatarColorSetting = 'auto' | AvatarColor

export const AVATAR_COLOR_SETTINGS: readonly AvatarColorSetting[] = ['auto', ...AVATAR_COLORS]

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

/** The colour a name gets unless one is chosen: always the same one for the same name. */
export function avatarColorFor(name: string): AvatarColor {
  let hash = 0
  for (const char of name.trim().toLowerCase()) {
    hash = (hash * 31 + char.codePointAt(0)!) >>> 0
  }
  return AVATAR_COLORS[hash % AVATAR_COLORS.length]!
}

/** The colour the avatar is drawn in: the chosen one, or the name's own. */
export function resolveAvatarColor(setting: AvatarColorSetting, name: string): AvatarColor {
  return setting === 'auto' ? avatarColorFor(name) : setting
}
