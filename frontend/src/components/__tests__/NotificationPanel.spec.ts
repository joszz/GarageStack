import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import { useVehicleStore } from '@/stores/vehicle'
import type { Vehicle } from '@/services/vehicleApi'
import en from '@/locales/en'
import NotificationPanel from '../NotificationPanel.vue'
import type { AppNotification } from '@/services/notificationsApi'
import { ApiError } from '@/services/apiCore'
import { resetConnection } from '@/composables/useConnection'
import { setBrowserOnline } from '@/composables/__tests__/connectionStub'
import { scrollToTheEnd } from '@/__tests__/fakeIntersectionObserver'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const notification: AppNotification = {
  id: 1,
  title: 'Low tyre pressure',
  body: 'Front left is at 1.9 bar',
  category: 'low-tyre',
  createdAt: '2026-10-15T08:00:00Z',
  isArchived: false,
}

function car(id: number, vin: string, model: string): Vehicle {
  return {
    id,
    vin,
    name: null,
    model,
    series: null,
    createdAt: '2026-01-01T00:00:00Z',
    vehicleType: 'bev',
    vehicleTypeOverride: null,
    hvBatteryCapacityKwh: null,
    supportsTargetSoc: false,
    hasPowerTailgate: false,
    seatHeatingMaxLevel: 3,
    hasSteeringWheelHeating: true,
    hasSunroof: false,
    canHeatBatteryNow: true,
  }
}

function mountPanel(props: Partial<InstanceType<typeof NotificationPanel>['$props']> = {}) {
  return mount(NotificationPanel, {
    props: { open: true, notifications: [], loading: false, ...props },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true, Teleport: true } },
    attachTo: document.body,
  })
}

describe('NotificationPanel', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('names the car a notification is about when the account has more than one', () => {
    useVehicleStore().vehicles = [
      car(1, 'VIN00000000000001', 'MG HS'),
      car(2, 'VIN00000000000002', 'MG4'),
    ]
    const wrapper = mountPanel({ notifications: [{ ...notification, vehicleId: 2 }] })

    expect(wrapper.find('.notif-item__car').text()).toBe('MG4')
    wrapper.unmount()
  })

  it('leaves the car out with one car on the account', () => {
    useVehicleStore().vehicles = [car(1, 'VIN00000000000001', 'MG4')]
    const wrapper = mountPanel({ notifications: [{ ...notification, vehicleId: 1 }] })

    expect(wrapper.find('.notif-item__car').exists()).toBe(false)
    wrapper.unmount()
  })

  it("says in the name of each row's buttons which notification they are for", () => {
    const names = mountPanel({ notifications: [notification] })
      .findAll('button')
      .map((button) => button.attributes('aria-label'))

    expect(names).toContain('Archive: Low tyre pressure')
    expect(names).toContain('Delete: Low tyre pressure')
  })

  it('says the list could not be loaded instead of claiming there is nothing, and offers a retry', async () => {
    const wrapper = mountPanel({ fetchError: new TypeError('Failed to fetch') })

    expect(wrapper.text()).toContain(en.errors.offline)
    expect(wrapper.text()).not.toContain(en.notifications.empty)

    await wrapper
      .findAll('button')
      .find((b) => b.text() === en.common.retry)!
      .trigger('click')
    expect(wrapper.emitted('retry')).toHaveLength(1)
    wrapper.unmount()
  })

  it('shows the empty state when the list loaded and is empty', () => {
    const wrapper = mountPanel()

    expect(wrapper.text()).toContain(en.notifications.empty)
    expect(wrapper.find('[role=alert]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('names why an action failed', () => {
    const wrapper = mountPanel({
      notifications: [notification],
      actionError: new ApiError(500, '/api/notifications/1/archive'),
    })

    expect(wrapper.find('[role=alert]').text()).toBe(en.errors.server)
    expect(wrapper.text()).toContain(notification.title)
    wrapper.unmount()
  })

  it('is a modal dialog that takes focus and closes on Escape', () => {
    const wrapper = mountPanel()
    const dialog = wrapper.find('[role=dialog]')

    expect(dialog.attributes('aria-modal')).toBe('true')
    expect(document.activeElement).toBe(dialog.element)

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    expect(wrapper.emitted('close')).toHaveLength(1)
    wrapper.unmount()
  })
})

describe('NotificationPanel tabs and bulk actions', () => {
  const archived: AppNotification = {
    ...notification,
    id: 2,
    title: 'Charging complete',
    isArchived: true,
  }

  beforeEach(() => {
    setActivePinia(createPinia())
  })

  function footerButton(wrapper: ReturnType<typeof mountPanel>, text: string) {
    return wrapper
      .find('.detail-modal__footer')
      .findAll('button')
      .find((b) => b.text() === text)
  }

  it('shows the active notifications first and the archived ones on their own tab', async () => {
    const wrapper = mountPanel({ notifications: [notification, archived] })
    const tabs = wrapper.findAll('[role=tab]')

    expect(tabs.map((tab) => tab.attributes('aria-label'))).toEqual([
      en.notifications.active,
      en.notifications.archived,
    ])
    expect(wrapper.findAll('.notif-item__title').map((n) => n.text())).toEqual([notification.title])

    await tabs[1]!.trigger('click')

    expect(wrapper.findAll('.notif-item__title').map((n) => n.text())).toEqual([archived.title])
    expect(wrapper.get('[role=tabpanel]').attributes('aria-labelledby')).toBe(
      tabs[1]!.attributes('id'),
    )
    wrapper.unmount()
  })

  it('shows a tab a page at a time, and the next page as the list scrolls to its end', async () => {
    const many = Array.from({ length: 12 }, (_, i) => ({ ...notification, id: i + 10 }))
    const wrapper = mountPanel({ notifications: many })
    await flushPromises()

    expect(wrapper.findAll('.notif-item')).toHaveLength(10)
    await scrollToTheEnd()
    expect(wrapper.findAll('.notif-item')).toHaveLength(12)
    wrapper.unmount()
  })

  it('stays where the list was scrolled to when one is archived or deleted', async () => {
    const many = Array.from({ length: 30 }, (_, i) => ({ ...notification, id: i + 10 }))
    const wrapper = mountPanel({ notifications: many })
    await flushPromises()
    await scrollToTheEnd()

    await wrapper.setProps({ notifications: many.slice(1) })
    expect(wrapper.findAll('.notif-item')).toHaveLength(20)
    wrapper.unmount()
  })

  it('deletes them all only at a second tap, saying there is no way back', async () => {
    const wrapper = mountPanel({ notifications: [notification] })

    await footerButton(wrapper, en.notifications.deleteAll)!.trigger('click')
    expect(wrapper.get('.confirm-hint').text()).toBe(en.notifications.deleteAllHint)
    expect(wrapper.emitted('deleteAll')).toBeUndefined()

    await footerButton(wrapper, en.notifications.confirmDeleteAll)!.trigger('click')
    expect(wrapper.emitted('deleteAll')).toEqual([[null]])
    expect(wrapper.find('.confirm-hint').exists()).toBe(false)
    wrapper.unmount()
  })

  it('archives them all only at a second tap', async () => {
    const wrapper = mountPanel({ notifications: [notification] })

    await footerButton(wrapper, en.notifications.archiveAll)!.trigger('click')
    expect(wrapper.emitted('archiveAll')).toBeUndefined()

    await footerButton(wrapper, en.notifications.confirmArchiveAll)!.trigger('click')
    expect(wrapper.emitted('archiveAll')).toEqual([[null]])
    wrapper.unmount()
  })

  it('offers no Archive all on the archived tab, and drops a question asked on the other tab', async () => {
    const wrapper = mountPanel({ notifications: [notification, archived] })

    await footerButton(wrapper, en.notifications.archiveAll)!.trigger('click')
    await wrapper.findAll('[role=tab]')[1]!.trigger('click')

    expect(wrapper.text()).not.toContain(en.notifications.confirmArchiveAll)
    expect(footerButton(wrapper, en.notifications.archiveAll)).toBeUndefined()
    expect(footerButton(wrapper, en.notifications.deleteAll)).toBeDefined()
    wrapper.unmount()
  })
})

describe('NotificationPanel car filter', () => {
  const first = car(1, 'VIN00000000000001', 'MG HS')
  const second = car(2, 'VIN00000000000002', 'MG4')
  const hs = { ...notification, id: 11, title: 'HS tyre', vehicleId: 1 }
  const mg4 = { ...notification, id: 12, title: 'MG4 tyre', vehicleId: 2 }
  const account = { ...notification, id: 13, title: 'MG sign-in failed', vehicleId: null }

  beforeEach(() => {
    setActivePinia(createPinia())
  })

  const titles = (wrapper: ReturnType<typeof mountPanel>) =>
    wrapper.findAll('.notif-item__title').map((n) => n.text())

  const cars = (wrapper: ReturnType<typeof mountPanel>) =>
    wrapper.get<HTMLSelectElement>('.notif-panel__cars')

  async function chooseCar(wrapper: ReturnType<typeof mountPanel>, label: string) {
    const option = cars(wrapper)
      .findAll('option')
      .find((o) => o.text() === label)!
    await cars(wrapper).setValue(option.element.value)
  }

  const footer = (wrapper: ReturnType<typeof mountPanel>, text: string) =>
    wrapper
      .find('.detail-modal__footer')
      .findAll('button')
      .find((b) => b.text() === text)

  async function confirmInFooter(
    wrapper: ReturnType<typeof mountPanel>,
    action: string,
    question: string,
  ) {
    await footer(wrapper, action)!.trigger('click')
    await footer(wrapper, question)!.trigger('click')
  }

  it('offers no filter with one car, and lists every notification', () => {
    useVehicleStore().vehicles = [first]
    const wrapper = mountPanel({ notifications: [hs, account] })

    expect(wrapper.find('.notif-panel__cars').exists()).toBe(false)
    expect(titles(wrapper)).toEqual(['HS tyre', 'MG sign-in failed'])
    wrapper.unmount()
  })

  it('archives and deletes everything with one car, as before the filter existed', async () => {
    useVehicleStore().vehicles = [first]
    const wrapper = mountPanel({ notifications: [hs, account] })

    await confirmInFooter(wrapper, en.notifications.archiveAll, en.notifications.confirmArchiveAll)
    await confirmInFooter(wrapper, en.notifications.deleteAll, en.notifications.confirmDeleteAll)

    expect(wrapper.emitted('archiveAll')).toEqual([[null]])
    expect(wrapper.emitted('deleteAll')).toEqual([[null]])
    wrapper.unmount()
  })

  it("starts on all cars, and shows one car's notifications with the account's own", async () => {
    useVehicleStore().vehicles = [first, second]
    const wrapper = mountPanel({ notifications: [hs, mg4, account] })

    expect(cars(wrapper).element.selectedOptions[0]!.text).toBe(en.notifications.scopeAll)
    expect(titles(wrapper)).toEqual(['HS tyre', 'MG4 tyre', 'MG sign-in failed'])

    await chooseCar(wrapper, 'MG4')

    expect(titles(wrapper)).toEqual(['MG4 tyre', 'MG sign-in failed'])
    wrapper.unmount()
  })

  it('archives and deletes only what it shows for the chosen car', async () => {
    useVehicleStore().vehicles = [first, second]
    const wrapper = mountPanel({ notifications: [hs, mg4, account] })

    await chooseCar(wrapper, 'MG HS')
    await confirmInFooter(wrapper, en.notifications.archiveAll, en.notifications.confirmArchiveAll)
    await confirmInFooter(wrapper, en.notifications.deleteAll, en.notifications.confirmDeleteAll)

    expect(wrapper.emitted('archiveAll')).toEqual([[1]])
    expect(wrapper.emitted('deleteAll')).toEqual([[1]])
    wrapper.unmount()
  })

  it('shows everything again once the account is down to one car, whatever was chosen', async () => {
    const vehicles = useVehicleStore()
    vehicles.vehicles = [first, second]
    const wrapper = mountPanel({ notifications: [hs, mg4, account] })
    await chooseCar(wrapper, 'MG4')

    vehicles.vehicles = [first]
    await flushPromises()

    expect(wrapper.find('.notif-panel__cars').exists()).toBe(false)
    expect(titles(wrapper)).toEqual(['HS tyre', 'MG4 tyre', 'MG sign-in failed'])
    wrapper.unmount()
  })

  // Otherwise a second tap would delete for the car chosen since, not the one the first tap saw.
  it('forgets a first tap made for another car', async () => {
    useVehicleStore().vehicles = [first, second]
    const wrapper = mountPanel({ notifications: [hs, mg4] })

    await footer(wrapper, en.notifications.deleteAll)!.trigger('click')
    await chooseCar(wrapper, 'MG4')

    expect(footer(wrapper, en.notifications.confirmDeleteAll)).toBeUndefined()
    await footer(wrapper, en.notifications.deleteAll)!.trigger('click')
    expect(wrapper.emitted('deleteAll')).toBeUndefined()
    wrapper.unmount()
  })

  it('opens on all cars again', async () => {
    useVehicleStore().vehicles = [first, second]
    const wrapper = mountPanel({ notifications: [hs, mg4] })
    await chooseCar(wrapper, 'MG4')

    await wrapper.setProps({ open: false })
    await wrapper.setProps({ open: true })

    expect(titles(wrapper)).toEqual(['HS tyre', 'MG4 tyre'])
    wrapper.unmount()
  })
})

describe('NotificationPanel without the server', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    setBrowserOnline(false)
  })
  afterEach(() => {
    vi.restoreAllMocks()
    resetConnection()
  })

  it('shows the notifications without archiving or deleting', () => {
    const wrapper = mountPanel({ notifications: [notification] })

    expect(wrapper.text()).toContain(notification.title)
    expect(wrapper.find('.notif-item__actions').exists()).toBe(false)
    expect(wrapper.find('.detail-modal__footer').findAll('button')).toHaveLength(0)
    wrapper.unmount()
  })
})
