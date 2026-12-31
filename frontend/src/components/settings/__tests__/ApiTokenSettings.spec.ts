import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type {
  ApiToken,
  ApiTokenOptions,
  CreatedApiToken,
  NewApiToken,
} from '@/services/apiTokensApi'
import ApiTokenSettings from '../ApiTokenSettings.vue'

const api = vi.hoisted(() => ({
  list: vi.fn<() => Promise<ApiToken[]>>(),
  create: vi.fn<(token: NewApiToken) => Promise<CreatedApiToken>>(),
  revoke: vi.fn<(id: number) => Promise<void>>(),
  options: vi.fn<() => Promise<ApiTokenOptions>>(),
}))
vi.mock('@/services/apiTokensApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/apiTokensApi')>()),
  apiTokensApi: api,
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const watch: ApiToken = {
  id: 1,
  name: 'Watch',
  prefix: 'gs_abc123',
  createdAt: '2026-10-01T08:00:00Z',
  lastUsedAt: null,
  scope: 'read',
  expiresAt: null,
}

async function render() {
  const wrapper = mount(ApiTokenSettings, {
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
  await flushPromises()
  return wrapper
}

describe('ApiTokenSettings', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    api.list.mockReset().mockResolvedValue([watch])
    api.create.mockReset()
    api.revoke.mockReset().mockResolvedValue()
    api.options.mockReset().mockResolvedValue({ referenceEnabled: true, commandsEnabled: false })
  })

  it('lists tokens by name and how they start, never the token itself', async () => {
    const wrapper = await render()

    expect(wrapper.text()).toContain('Watch')
    expect(wrapper.text()).toContain('gs_abc123…')
    expect(wrapper.text()).toContain(en.settings.apiTokens.neverUsed)
  })

  // The API serves the reference page itself, so the link leaves the app in a tab of its own.
  it('links to the API reference in a new tab where the deployment serves it', async () => {
    const wrapper = await render()

    const link = wrapper.find('a.api-token-reference')
    expect(link.attributes('href')).toBe('/api/reference/')
    expect(link.attributes('target')).toBe('_blank')
    expect(link.attributes('rel')).toBe('noopener')
    expect(link.text()).toBe(en.settings.apiTokens.reference)
  })

  it('shows no link to the API reference where the deployment does not serve it', async () => {
    api.options.mockResolvedValue({ referenceEnabled: false, commandsEnabled: false })
    const wrapper = await render()

    expect(wrapper.find('a.api-token-reference').exists()).toBe(false)
  })

  it('shows no link to the API reference when the API cannot say', async () => {
    api.options.mockRejectedValue(new Error('offline'))
    const wrapper = await render()

    expect(wrapper.find('a.api-token-reference').exists()).toBe(false)
    expect(wrapper.find('[role="alert"]').exists()).toBe(false)
  })

  it('shows a new token once, to copy, and adds it to the list', async () => {
    api.create.mockResolvedValue({
      details: { ...watch, id: 2, name: 'Home Assistant', prefix: 'gs_xyz789' },
      token: 'gs_xyz789-the-whole-secret',
    })
    const wrapper = await render()

    await wrapper.find('input').setValue('  Home Assistant ')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(api.create).toHaveBeenCalledWith({ name: 'Home Assistant', scope: 'read' })
    const shown = wrapper.find<HTMLInputElement>('input[readonly]')
    expect(shown.element.value).toBe('gs_xyz789-the-whole-secret')
    expect(wrapper.text()).toContain(en.settings.apiTokens.copyNow)
    expect(wrapper.text().indexOf('Home Assistant')).toBeLessThan(wrapper.text().indexOf('Watch'))
  })

  const choice = (wrapper: Awaited<ReturnType<typeof render>>, text: string) =>
    wrapper.findAll('button').find((b) => b.text() === text)

  it('offers a token that sends commands only where the deployment allows it', async () => {
    const wrapper = await render()

    expect(choice(wrapper, en.settings.apiTokens.scopeCommands)).toBeUndefined()
  })

  // What it can do is said before it is made, and it always ends.
  it('makes a token that sends commands for the chosen time, then goes back to read only', async () => {
    api.options.mockResolvedValue({ referenceEnabled: false, commandsEnabled: true })
    api.create.mockResolvedValue({ details: { ...watch, id: 3, name: 'Button' }, token: 'gs_new' })
    const wrapper = await render()

    expect(wrapper.text()).not.toContain(en.settings.apiTokens.commandsDesc)
    await choice(wrapper, en.settings.apiTokens.scopeCommands)!.trigger('click')
    expect(wrapper.text()).toContain(en.settings.apiTokens.commandsDesc)
    await choice(wrapper, '30 days')!.trigger('click')
    await wrapper.find('input').setValue('Button')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(api.create).toHaveBeenCalledWith({
      name: 'Button',
      scope: 'commands',
      expiresInDays: 30,
    })
    expect(wrapper.text()).not.toContain(en.settings.apiTokens.commandsDesc)
  })

  it('says of a token that it sends commands, and whether it has ended', async () => {
    const button: ApiToken = { ...watch, name: 'Button', scope: 'commands' }
    api.list.mockResolvedValue([
      { ...button, id: 1, expiresAt: '2999-01-01T00:00:00Z' },
      { ...button, id: 2, expiresAt: '2020-01-01T00:00:00Z' },
      { ...watch, id: 3 },
    ])
    const wrapper = await render()

    const [working, ended, plain] = wrapper.findAll('.api-token-row')
    expect(working!.text()).toContain('sends commands · works until')
    expect(working!.find('.text-danger').exists()).toBe(false)
    expect(ended!.find('.text-danger').text()).toContain('stopped working')
    expect(plain!.text()).not.toContain('sends commands')
  })

  // An assistant's MCP client is given the address with a token, so it is there to copy.
  it('offers the MCP server address to copy, with a link to how to set it up', async () => {
    const wrapper = await render()

    const address = wrapper.find<HTMLInputElement>(
      `input[aria-label="${en.settings.apiTokens.mcpAddress}"]`,
    )
    expect(address.element.value).toBe(`${window.location.origin}/api/mcp`)
    expect(wrapper.text()).toContain(en.settings.apiTokens.mcpDesc)
    const help = wrapper.findAll('a').find((a) => a.text() === en.settings.apiTokens.mcpHelp)!
    expect(help.attributes('href')).toMatch(/documentation\/MCP\.md$/)
    expect(help.attributes('target')).toBe('_blank')
  })

  it('revokes on the second tap only', async () => {
    const wrapper = await render()
    const revoke = () => wrapper.findAll('button').find((b) => b.text().startsWith('Revoke'))!

    await revoke().trigger('click')
    expect(api.revoke).not.toHaveBeenCalled()
    expect(revoke().text()).toBe(en.settings.apiTokens.confirmRevoke)

    await revoke().trigger('click')
    await flushPromises()

    expect(api.revoke).toHaveBeenCalledWith(1)
    expect(wrapper.text()).toContain(en.settings.apiTokens.none)
  })

  it('names why a token could not be made', async () => {
    const { ApiError } = await import('@/services/apiCore')
    api.create.mockRejectedValue(new ApiError(400, '/api/tokens', { code: 'token.tooMany' }))
    const wrapper = await render()

    await wrapper.find('input').setValue('One too many')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[role=alert]').text()).toBe(en.errors.codes.token.tooMany)
  })
})
