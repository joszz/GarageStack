import type { ReleaseNote } from '@/services/updatesApi'

/** A run of text in one style. A link always has an https address. */
export interface TextPart {
  text: string
  strong?: boolean
  emphasis?: boolean
  code?: boolean
  href?: string
}

/** What a list of notes is drawn as: its items gathered into lists, the rest as they come. */
export type NoteBlock =
  | { kind: 'list'; items: { text: string; items: string[] }[] }
  | { kind: 'heading' | 'paragraph' | 'code'; text: string }

// `code`, **bold**, *emphasis* and [a link](address): all the inline Markdown release notes use.
const INLINE = /`([^`]+)`|\*\*(.+?)\*\*|\*([^*\s][^*]*)\*|\[([^\]]+)\]\(([^)\s]+)\)/g

/**
 * Splits a line of release notes into runs of text, so they are drawn as elements of our own and
 * nothing in them is ever read as HTML. A mark that is never closed stays as it is typed.
 */
export function parseInline(text: string, style: Omit<TextPart, 'text'> = {}): TextPart[] {
  const parts: TextPart[] = []
  let end = 0
  for (const match of text.matchAll(INLINE)) {
    if (match.index > end) parts.push({ ...style, text: text.slice(end, match.index) })
    end = match.index + match[0].length

    const [, code, strong, emphasis, label, address] = match
    if (code !== undefined) parts.push({ ...style, code: true, text: code })
    else if (strong !== undefined) parts.push(...parseInline(strong, { ...style, strong: true }))
    else if (emphasis !== undefined)
      parts.push(...parseInline(emphasis, { ...style, emphasis: true }))
    else if (label !== undefined)
      parts.push(
        ...parseInline(
          label,
          address?.startsWith('https://') ? { ...style, href: address } : style,
        ),
      )
  }
  if (end < text.length) parts.push({ ...style, text: text.slice(end) })
  return parts
}

export function noteBlocks(notes: readonly ReleaseNote[]): NoteBlock[] {
  const blocks: NoteBlock[] = []
  for (const { kind, text } of notes) {
    const last = blocks[blocks.length - 1]
    if (kind === 'subItem' && last?.kind === 'list')
      last.items[last.items.length - 1]!.items.push(text)
    else if (kind === 'item' || kind === 'subItem') {
      if (last?.kind === 'list') last.items.push({ text, items: [] })
      else blocks.push({ kind: 'list', items: [{ text, items: [] }] })
    } else blocks.push({ kind, text })
  }
  return blocks
}
