import { describe, expect, it } from 'vitest'
import { noteBlocks, parseInline } from '../releaseNotes'

describe('parseInline', () => {
  it('splits bold, code, emphasis and links from the text around them', () => {
    expect(
      parseInline('**Offline**: set `TZ`, *really*, see [the guide](https://a.test/b).'),
    ).toEqual([
      { text: 'Offline', strong: true },
      { text: ': set ' },
      { text: 'TZ', code: true },
      { text: ', ' },
      { text: 'really', emphasis: true },
      { text: ', see ' },
      { text: 'the guide', href: 'https://a.test/b' },
      { text: '.' },
    ])
  })

  it('keeps a style around the ones inside it', () => {
    expect(parseInline('**Set `TZ` in [`.env`](https://a.test)**')).toEqual([
      { text: 'Set ', strong: true },
      { text: 'TZ', strong: true, code: true },
      { text: ' in ', strong: true },
      { text: '.env', strong: true, code: true, href: 'https://a.test' },
    ])
  })

  // The notes come from outside: only a plain https address is ever followed.
  it.each(['javascript:alert(1)', 'http://a.test', '//a.test', 'docs/a.md', 'data:text/html,x'])(
    'does not link to %s',
    (address) => {
      expect(parseInline(`[click](${address.replace(/[()]/g, '')})`)).toEqual([{ text: 'click' }])
    },
  )

  it('leaves what is no markup as it was typed', () => {
    for (const text of ['2 * 3 * 4', '**open', '<b>x</b>', 'a_b_c', ''])
      expect(
        parseInline(text)
          .map((part) => part.text)
          .join(''),
      ).toBe(text)
    expect(parseInline('2 * 3 * 4')).toEqual([{ text: '2 * 3 * 4' }])
  })
})

describe('noteBlocks', () => {
  it('gathers items into lists, broken by a heading, with sub-items under their item', () => {
    expect(
      noteBlocks([
        { kind: 'item', text: 'a' },
        { kind: 'subItem', text: 'a1' },
        { kind: 'item', text: 'b' },
        { kind: 'heading', text: 'In the app' },
        { kind: 'item', text: 'c' },
        { kind: 'code', text: 'docker compose pull' },
      ]),
    ).toEqual([
      {
        kind: 'list',
        items: [
          { text: 'a', items: ['a1'] },
          { text: 'b', items: [] },
        ],
      },
      { kind: 'heading', text: 'In the app' },
      { kind: 'list', items: [{ text: 'c', items: [] }] },
      { kind: 'code', text: 'docker compose pull' },
    ])
  })

  it('draws a sub-item without an item as an item', () => {
    expect(noteBlocks([{ kind: 'subItem', text: 'a' }])).toEqual([
      { kind: 'list', items: [{ text: 'a', items: [] }] },
    ])
  })
})
