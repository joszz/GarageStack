import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { CreatedWebhook, Webhook, WebhookInput } from '@/services/webhooksApi'
import WebhookSettings from '../WebhookSettings.vue'

const api = vi.hoisted(() => ({
  list: vi.fn<() => Promise<Webhook[]>>(),
  add: vi.fn<(input: WebhookInput) => Promise<CreatedWebhook>>(),
  change: vi.fn<(id: number, input: WebhookInput) => Promise<Webhook>>(),
  remove: vi.fn<(id: number) => Promise<void>>(),
  test: vi.fn<(id: number) => Promise<Webhook>>(),
}))
vi.mock('@/services/webhooksApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/webhooksApi')>()),
  webhooksApi: api,
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const homeAssistant: Webhook = {
  id: 1,
  name: 'Home Assistant',
  url: 'http://homeassistant.example:8123/api/webhook/a-secret-key',
  categories: ['low-tyre', 'rdw'],
  createdAt: '2026-12-01T08:00:00Z',
  lastDelivery: null,
}

async function render() {
  const wrapper = mount(WebhookSettings, {
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
  await flushPromises()
  const button = (text: string) => wrapper.findAll('button').find((b) => b.text() === text)!
  return { wrapper, button }
}

describe('WebhookSettings', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    api.list.mockReset().mockResolvedValue([homeAssistant])
    api.add.mockReset()
    api.change.mockReset()
    api.remove.mockReset().mockResolvedValue()
    api.test.mockReset()
  })

  it('lists where each one goes, without the key in its address', async () => {
    const { wrapper } = await render()

    expect(wrapper.text()).toContain('homeassistant.example:8123 · 2 types')
    expect(wrapper.text()).not.toContain('a-secret-key')
  })

  it('adds one for every type, and shows its secret once', async () => {
    api.add.mockImplementation(async (input) => ({
      webhook: { ...homeAssistant, ...input, id: 2 },
      secret: 'whsec_abc',
    }))
    const { wrapper, button } = await render()
    await button(en.webhooks.add).trigger('click')
    const [name, url] = wrapper.findAll('form input')
    await name!.setValue(' Node-RED ')
    await url!.setValue('http://nodered.example/car')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(api.add).toHaveBeenCalledWith({
      name: 'Node-RED',
      url: 'http://nodered.example/car',
      categories: [],
    })
    expect(wrapper.get<HTMLInputElement>('[role="status"] input').element.value).toBe('whsec_abc')
    expect(wrapper.find('form').exists()).toBe(false)
  })

  // No type at all would mean every type to the server.
  it('does not save "only these" with none chosen', async () => {
    const { wrapper, button } = await render()
    await button(en.webhooks.add).trigger('click')
    const [name, url] = wrapper.findAll('form input')
    await name!.setValue('x')
    await url!.setValue('http://x.example')
    await button(en.webhooks.someTypes).trigger('click')
    expect(wrapper.get('form [type="submit"]').attributes('disabled')).toBeDefined()

    await button(en.notifications.categories.lowTyre).trigger('click')
    expect(wrapper.get('form [type="submit"]').attributes('disabled')).toBeUndefined()
  })

  it.each([
    [{ delivered: true, statusCode: 200 }, 'arrived'],
    [{ delivered: false, statusCode: 404 }, 'with code 404'],
    [{ delivered: false, statusCode: null }, 'no answer'],
  ])('says how a test went: %o', async (delivery, text) => {
    api.test.mockResolvedValue({
      ...homeAssistant,
      lastDelivery: { at: '2026-12-31T12:00:00Z', ...delivery },
    })
    const { wrapper, button } = await render()
    await button(en.webhooks.test).trigger('click')
    await flushPromises()

    expect(wrapper.get('[aria-live="polite"]').text()).toContain(text)
  })

  it('changes one in place', async () => {
    api.change.mockImplementation(async (_, input) => ({ ...homeAssistant, ...input }))
    const { wrapper, button } = await render()
    await wrapper.get('[aria-label="Edit Home Assistant"]').trigger('click')
    await button(en.webhooks.allTypes).trigger('click')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(api.change).toHaveBeenCalledWith(1, {
      name: homeAssistant.name,
      url: homeAssistant.url,
      categories: [],
    })
    expect(wrapper.text()).toContain(en.webhooks.allTypes)
  })

  it('deletes one at the second tap', async () => {
    const { wrapper } = await render()
    await wrapper.get('[aria-label="Delete Home Assistant"]').trigger('click')
    expect(api.remove).not.toHaveBeenCalled()
    await wrapper.get('[aria-label^="Delete Home Assistant?"]').trigger('click')
    await flushPromises()

    expect(api.remove).toHaveBeenCalledWith(1)
    expect(wrapper.find('.webhook-item').exists()).toBe(false)
  })

  it('says why something failed', async () => {
    api.test.mockRejectedValue(new Error('boom'))
    const { wrapper, button } = await render()
    await button(en.webhooks.test).trigger('click')
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
  })
})
