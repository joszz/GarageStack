import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  CARD_HEIGHT,
  CARD_WIDTH,
  drawReviewCard,
  reviewCardPng,
  shareOrSave,
  type CardContext,
  type ReviewCard,
} from '@/utils/yearReviewImage'

const card: ReviewCard = {
  title: 'Year in review',
  year: '2026',
  stats: [
    { value: '12,345', label: 'km' },
    { value: '420', label: 'Trips' },
  ],
  lines: ['Longest trip: 310 km', 'Busiest month: July'],
  footer: 'Made with GarageStack',
}
const colours = { background: '#fff', text: '#111', muted: '#666', accent: '#0ea5e9' }

// Records what is written where, which is all the card does with its context.
function recorder() {
  const texts: { text: string; x: number; y: number }[] = []
  const rects: number[][] = []
  const ctx: CardContext = {
    fillStyle: '',
    font: '',
    textAlign: 'start',
    textBaseline: 'alphabetic',
    fillRect: (...args: number[]) => void rects.push(args),
    fillText: (text: string, x: number, y: number) => void texts.push({ text, x, y }),
  }
  return { ctx, texts, rects }
}

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('drawReviewCard', () => {
  it('fills the whole card, then writes every text on it', () => {
    const { ctx, texts, rects } = recorder()
    drawReviewCard(ctx, card, colours)
    expect(rects[0]).toEqual([0, 0, CARD_WIDTH, CARD_HEIGHT])
    expect(texts.map((t) => t.text)).toEqual([
      'Year in review',
      '2026',
      '12,345',
      'km',
      '420',
      'Trips',
      'Longest trip: 310 km',
      'Busiest month: July',
      'Made with GarageStack',
    ])
    for (const { x, y } of texts) {
      expect(x).toBeGreaterThanOrEqual(0)
      expect(x).toBeLessThan(CARD_WIDTH)
      expect(y).toBeLessThan(CARD_HEIGHT)
    }
  })

  it('puts the stats in two columns, side by side', () => {
    const { ctx, texts } = recorder()
    drawReviewCard(ctx, card, colours)
    const first = texts.find((t) => t.text === '12,345')!
    const second = texts.find((t) => t.text === '420')!
    expect(second.y).toBe(first.y)
    expect(second.x).toBeGreaterThan(first.x)
  })
})

describe('reviewCardPng', () => {
  it('gives nothing where the browser draws no canvas', async () => {
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(null)
    await expect(reviewCardPng(card, colours)).resolves.toBeNull()
  })
})

describe('shareOrSave', () => {
  const png = new Blob(['png'], { type: 'image/png' })

  it('hands the picture to the share sheet where the device shares files', async () => {
    const share = vi.fn<(data: ShareData) => Promise<void>>().mockResolvedValue()
    vi.stubGlobal('navigator', { canShare: () => true, share })
    await shareOrSave(png, 'garagestack-2026.png', 'Year in review 2026')
    expect(share).toHaveBeenCalledOnce()
    expect(share.mock.calls[0]![0].files![0]!.name).toBe('garagestack-2026.png')
  })

  it('downloads the picture where the device cannot share files', async () => {
    vi.stubGlobal('navigator', {})
    URL.createObjectURL = vi.fn<(obj: Blob) => string>().mockReturnValue('blob:card')
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    await shareOrSave(png, 'garagestack-2026.png', 'Year in review 2026')
    expect(click).toHaveBeenCalledOnce()
    expect((click.mock.contexts[0] as HTMLAnchorElement).download).toBe('garagestack-2026.png')
  })
})
