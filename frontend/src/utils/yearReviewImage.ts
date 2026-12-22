/**
 * The year in review as one picture, for sharing where a link to a self-hosted page would not
 * open: a portrait card with the year, the big numbers and a few lines of facts. The page hands it
 * text already in the reader's language and units, so drawing only places it.
 */

/** A big number with what it counts. */
export interface ReviewCardStat {
  value: string
  label: string
}

export interface ReviewCard {
  title: string
  year: string
  stats: readonly ReviewCardStat[]
  lines: readonly string[]
  footer: string
}

/** The colours the card is drawn in, from the theme's tokens. */
export interface ReviewCardColours {
  background: string
  text: string
  muted: string
  accent: string
}

/** The part of a canvas context the card draws with, so a test can record it. */
export type CardContext = Pick<
  CanvasRenderingContext2D,
  'fillStyle' | 'font' | 'textAlign' | 'textBaseline' | 'fillRect' | 'fillText'
>

export const CARD_WIDTH = 1080
export const CARD_HEIGHT = 1350

const MARGIN = 90
const FONT = 'system-ui, -apple-system, "Segoe UI", sans-serif'

/** Draws `card` on a CARD_WIDTH by CARD_HEIGHT canvas. */
export function drawReviewCard(ctx: CardContext, card: ReviewCard, colours: ReviewCardColours) {
  ctx.fillStyle = colours.background
  ctx.fillRect(0, 0, CARD_WIDTH, CARD_HEIGHT)
  ctx.fillStyle = colours.accent
  ctx.fillRect(0, 0, CARD_WIDTH, 16)
  ctx.textAlign = 'left'
  ctx.textBaseline = 'alphabetic'

  ctx.fillStyle = colours.muted
  ctx.font = `600 44px ${FONT}`
  ctx.fillText(card.title, MARGIN, 160)
  ctx.fillStyle = colours.text
  ctx.font = `800 170px ${FONT}`
  ctx.fillText(card.year, MARGIN, 330)

  // Two columns of big numbers, each with its label under it.
  const columnWidth = (CARD_WIDTH - 2 * MARGIN) / 2
  card.stats.forEach((stat, i) => {
    const x = MARGIN + (i % 2) * columnWidth
    const y = 500 + Math.floor(i / 2) * 190
    ctx.fillStyle = colours.text
    ctx.font = `700 84px ${FONT}`
    ctx.fillText(stat.value, x, y, columnWidth - 30)
    ctx.fillStyle = colours.muted
    ctx.font = `500 34px ${FONT}`
    ctx.fillText(stat.label, x, y + 52, columnWidth - 30)
  })

  const linesTop = 500 + Math.ceil(card.stats.length / 2) * 190 + 40
  ctx.font = `500 38px ${FONT}`
  card.lines.forEach((line, i) => {
    ctx.fillStyle = colours.accent
    ctx.fillRect(MARGIN, linesTop + i * 70 - 22, 10, 10)
    ctx.fillStyle = colours.text
    ctx.fillText(line, MARGIN + 34, linesTop + i * 70, CARD_WIDTH - 2 * MARGIN - 34)
  })

  ctx.fillStyle = colours.muted
  ctx.font = `600 32px ${FONT}`
  ctx.fillText(card.footer, MARGIN, CARD_HEIGHT - 50)
}

/** The card as a PNG, or null where the browser draws no canvas. */
export function reviewCardPng(card: ReviewCard, colours: ReviewCardColours): Promise<Blob | null> {
  const canvas = document.createElement('canvas')
  canvas.width = CARD_WIDTH
  canvas.height = CARD_HEIGHT
  const ctx = canvas.getContext('2d')
  if (!ctx) return Promise.resolve(null)
  drawReviewCard(ctx, card, colours)
  return new Promise((resolve) => canvas.toBlob(resolve, 'image/png'))
}

/**
 * Shares the picture where the device can share files (a phone's share sheet), and otherwise
 * saves it.
 */
export async function shareOrSave(png: Blob, fileName: string, title: string): Promise<void> {
  const file = new File([png], fileName, { type: 'image/png' })
  if (navigator.canShare?.({ files: [file] })) {
    try {
      await navigator.share({ files: [file], title })
      return
    } catch (e) {
      // Closing the share sheet is a choice, not a failure.
      if (e instanceof DOMException && e.name === 'AbortError') return
    }
  }
  const url = URL.createObjectURL(png)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  link.click()
  // Some browsers start the download after the click returns, so the address stays a while.
  setTimeout(() => URL.revokeObjectURL(url), 10_000)
}
