import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import { removeVibrate, stubVibrate } from '@/utils/__tests__/vibrateStub'
import EditableCardGrid from '../EditableCardGrid.vue'

// Dragging is the library's business; the grid only has to be there, and say how a drag goes.
const Draggable = defineComponent({
  name: 'VueDraggable',
  emits: ['start', 'change', 'end'],
  setup:
    (_, { slots }) =>
    () =>
      h('div', slots.default?.()),
})
vi.mock('vue-draggable-plus', () => ({
  get VueDraggable() {
    return Draggable
  },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
type Card = { id: string; visible: boolean }
let wrapper: VueWrapper | undefined

function mountGrid(outOfSight: string[] = []) {
  const cards = ref<Card[]>(['doors', 'tyres', 'lights'].map((id) => ({ id, visible: true })))
  wrapper = mount(
    () =>
      h(
        EditableCardGrid as never,
        {
          modelValue: cards.value,
          'onUpdate:modelValue': (next: Card[]) => (cards.value = next),
          labelOf: (card: Card) => card.id,
          isShown: (card: Card) => !outOfSight.includes(card.id),
          class: 'status-grid',
        },
        { default: ({ item }: { item: Card }) => h('button', item.id) },
      ),
    {
      global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
      attachTo: document.body,
    },
  )
  const handle = (id: string) => wrapper!.get(`[data-card="${id}"] .card-slot__handle`)
  const order = () => cards.value.map(({ id }) => id)
  const news = () => wrapper!.get('[role="status"]').text()
  return { wrapper, handle, order, news }
}

afterEach(() => {
  wrapper?.unmount()
  removeVibrate()
  vi.useRealTimers()
})

describe('EditableCardGrid', () => {
  it('moves a card with the arrow keys, keeps the focus on it and says where it is', async () => {
    const { handle, order, news } = mountGrid()

    await handle('doors').trigger('keydown', { key: 'ArrowRight' })
    await flushPromises()

    expect(order()).toEqual(['tyres', 'doors', 'lights'])
    expect(document.activeElement).toBe(handle('doors').element)
    expect(news()).toBe('doors is now number 2 of 3.')

    await handle('doors').trigger('keydown', { key: 'ArrowUp' })
    expect(order()).toEqual(['doors', 'tyres', 'lights'])
  })

  it('is felt as a card is picked up, takes a place and is dropped', () => {
    vi.useFakeTimers()
    const vibrate = stubVibrate()
    const drag = mountGrid().wrapper.getComponent(Draggable)

    for (const moment of ['start', 'change', 'change', 'end'] as const) {
      drag.vm.$emit(moment)
      vi.advanceTimersByTime(200)
    }

    expect(vibrate).toHaveBeenCalledTimes(4)
  })

  it('stays put at either end', async () => {
    const { handle, order } = mountGrid()

    await handle('doors').trigger('keydown', { key: 'ArrowLeft' })
    await handle('lights').trigger('keydown', { key: 'ArrowDown' })

    expect(order()).toEqual(['doors', 'tyres', 'lights'])
  })

  it('passes the cards that are out of sight in one step', async () => {
    const { handle, order, news } = mountGrid(['tyres'])

    await handle('doors').trigger('keydown', { key: 'ArrowRight' })
    await flushPromises()

    expect(order()).toEqual(['tyres', 'lights', 'doors'])
    expect(news()).toBe('doors is now number 2 of 2.')
  })

  it('puts a card in the place of another by pressing the two handles', async () => {
    const { handle, order, news } = mountGrid()

    await handle('lights').trigger('click')
    expect(handle('lights').attributes('aria-pressed')).toBe('true')
    expect(news()).toContain('lights picked up')
    await handle('doors').trigger('keydown', { key: 'Enter' })

    expect(order()).toEqual(['lights', 'doors', 'tyres'])
    expect(handle('lights').attributes('aria-pressed')).toBe('false')
  })

  it('puts a card down again where it was by pressing its own handle twice', async () => {
    const { handle, order } = mountGrid()

    await handle('doors').trigger('click')
    await handle('doors').trigger('click')

    expect(order()).toEqual(['doors', 'tyres', 'lights'])
    expect(handle('doors').attributes('aria-pressed')).toBe('false')
  })

  it('names each button after its card and keeps the card itself out of reach', () => {
    const { wrapper, handle } = mountGrid()

    expect(handle('doors').attributes('aria-label')).toBe('Move doors')
    expect(wrapper.get('[data-card="doors"] .card-slot__badge').attributes('aria-label')).toBe(
      'Hide doors',
    )
    expect(wrapper.get('.card-slot__content').attributes('inert')).toBeDefined()
    expect(wrapper.find('.status-grid').exists()).toBe(true)
  })
})
