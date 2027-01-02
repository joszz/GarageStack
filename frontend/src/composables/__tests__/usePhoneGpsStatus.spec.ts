import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import en from '@/locales/en'
import { dawarichApi, type PhoneGpsStatus } from '@/services/dawarichApi'
import PhoneGpsNotice from '@/components/PhoneGpsNotice.vue'

vi.mock('@/services/dawarichApi', () => ({
  dawarichApi: { fusion: vi.fn<typeof dawarichApi.fusion>() },
}))

const paused = (waitingTrips: number, reason = 'unreachable'): PhoneGpsStatus =>
  ({
    paused: { reason, since: '2026-12-29T22:02:00Z' },
    waitingTrips,
  }) as PhoneGpsStatus

async function notice(status: PhoneGpsStatus | Error) {
  if (status instanceof Error) vi.mocked(dawarichApi.fusion).mockRejectedValue(status)
  else vi.mocked(dawarichApi.fusion).mockResolvedValue(status)
  const wrapper = mount(PhoneGpsNotice, {
    global: {
      plugins: [createI18n({ legacy: false, locale: 'en', messages: { en } })],
      stubs: { FontAwesomeIcon: true },
    },
  })
  await flushPromises()
  return wrapper.find('.page-notice')
}

describe('the phone GPS notice', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('says why trips wait and how many, until phone GPS works again', async () => {
    const one = (await notice(paused(1))).text()
    expect(one).toContain('Dawarich cannot be reached')
    expect(one).toContain('1 trip is waiting')

    expect((await notice(paused(4, 'badKey'))).text()).toMatch(
      /refuses the API key.*4 trips are waiting/,
    )

    expect((await notice({ paused: null, waitingTrips: 0 })).exists()).toBe(false)
  })

  it('stays out of the trip log while no trip waits', async () => {
    expect((await notice(paused(0))).exists()).toBe(false)
  })

  it('keeps what it knew while the server does not answer', async () => {
    await notice(paused(2))

    expect((await notice(new TypeError('Failed to fetch'))).text()).toContain('2 trips')
  })
})
