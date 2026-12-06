import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import en from '@/locales/en.json'
import FavouriteRouteDialog from '../FavouriteRouteDialog.vue'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import { favouriteRoute } from '@/services/__tests__/favouriteRouteFixtures'
import { routeInput } from '@/utils/favouriteRoutes'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const route = favouriteRoute()

function mountDialog(props: Partial<{ routeId: number | null; name: string }> = {}) {
  return mount(FavouriteRouteDialog, {
    props: {
      open: false,
      vin: 'VIN1',
      draft: { ...routeInput(route), name: props.name ?? route.name },
      routeId: props.routeId ?? null,
    },
    global: {
      plugins: [i18n],
      stubs: { FontAwesomeIcon: true, Teleport: true, Transition: false },
    },
  })
}

async function open(wrapper: ReturnType<typeof mountDialog>) {
  await wrapper.setProps({ open: true })
  await flushPromises()
}

function button(wrapper: ReturnType<typeof mountDialog>, text: string) {
  return wrapper.findAll('button').find((b) => b.text() === text)
}

describe('FavouriteRouteDialog', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('opens on the draft, and saves it with the name trimmed and the choices made', async () => {
    const store = useFavouriteRoutesStore()
    const save = vi.spyOn(store, 'saveRoute').mockResolvedValue(route)
    const wrapper = mountDialog({ name: 'Amsterdam to Utrecht' })
    await open(wrapper)

    expect((wrapper.get('#favourite-route-name').element as HTMLInputElement).value).toBe(
      'Amsterdam to Utrecht',
    )
    await wrapper.get('#favourite-route-name').setValue('  Office  ')
    // Both ways off, and a notification after each run on.
    const [bothWays, notify] = wrapper.findAll('input[role="switch"]')
    await bothWays!.setValue(false)
    await notify!.setValue(true)
    await button(wrapper, 'Save')!.trigger('click')
    await flushPromises()

    expect(save).toHaveBeenCalledWith(
      'VIN1',
      { ...routeInput(route), name: 'Office', bothWays: false, notify: true },
      undefined,
    )
    expect(wrapper.emitted('saved')).toEqual([[route]])
    expect(button(wrapper, 'Remove')).toBeUndefined()
  })

  it('asks for a name before saving', async () => {
    const save = vi.spyOn(useFavouriteRoutesStore(), 'saveRoute')
    const wrapper = mountDialog({ name: '' })
    await open(wrapper)

    await button(wrapper, 'Save')!.trigger('click')

    expect(save).not.toHaveBeenCalled()
    expect(wrapper.get('[role="alert"]').text()).toBe(en.routes.form.nameRequired)
  })

  it('stays open with the reason when the server refuses', async () => {
    const store = useFavouriteRoutesStore()
    vi.spyOn(store, 'saveRoute').mockImplementation(async () => {
      store.actionError = new Error('refused')
      return null
    })
    const wrapper = mountDialog()
    await open(wrapper)

    await button(wrapper, 'Save')!.trigger('click')
    await flushPromises()

    expect(wrapper.emitted('saved')).toBeUndefined()
    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
  })

  it('changes a saved route, and removes one only after a second tap', async () => {
    const store = useFavouriteRoutesStore()
    const save = vi.spyOn(store, 'saveRoute').mockResolvedValue(route)
    const remove = vi.spyOn(store, 'removeRoute').mockResolvedValue(true)
    const wrapper = mountDialog({ routeId: 1 })
    await open(wrapper)

    await button(wrapper, 'Save')!.trigger('click')
    await flushPromises()
    expect(save).toHaveBeenCalledWith('VIN1', routeInput(route), 1)

    await button(wrapper, 'Remove')!.trigger('click')
    expect(remove).not.toHaveBeenCalled()
    await button(wrapper, 'Remove?')!.trigger('click')
    await flushPromises()

    expect(remove).toHaveBeenCalledWith('VIN1', 1)
    expect(wrapper.emitted('removed')).toEqual([[1]])
  })
})
