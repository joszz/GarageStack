import { describe, it, expect, beforeEach, vi } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import LoginView from '@/views/LoginView.vue'
import { ApiError } from '@/services/apiCore'
import { authApi } from '@/services/authApi'
import type { AuthConfigResponse, LoginResponse, MeResponse } from '@/services/authApi'
import { redirectTo } from '@/utils/navigation'

const mockRoute: { query: Record<string, string> } = { query: {} }
const routerReplace = vi.fn<(to: string) => Promise<void>>()

vi.mock('vue-router', () => ({
  useRouter: () => ({ replace: routerReplace }),
  useRoute: () => mockRoute,
}))

vi.mock('@/utils/navigation', () => ({ redirectTo: vi.fn<(url: string) => void>() }))

// Keep the real oidcLoginUrl builder: the URL it produces is part of what these tests assert.
vi.mock('@/services/authApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/authApi')>()),
  authApi: {
    config: vi.fn<() => Promise<AuthConfigResponse>>(),
    login: vi.fn<() => Promise<LoginResponse>>(),
    logout: vi.fn<() => Promise<void>>(),
    me: vi.fn<() => Promise<MeResponse>>(),
  },
}))

const FaStub = { template: '<i />', props: ['icon', 'spin'] }

const i18n = createI18n({ legacy: false, locale: 'en', fallbackLocale: 'en', messages: { en } })

const oidcConfig: AuthConfigResponse = {
  passwordLoginEnabled: false,
  oidcEnabled: true,
  oidcProviderName: 'Authentik',
  oidcAutoLogin: false,
}

const passwordConfig: AuthConfigResponse = {
  passwordLoginEnabled: true,
  oidcEnabled: false,
  oidcProviderName: null,
  oidcAutoLogin: false,
}

function mountComponent() {
  return mount(LoginView, {
    global: {
      plugins: [createPinia(), i18n],
      stubs: { FontAwesomeIcon: FaStub },
    },
  })
}

async function mountLogin(config: AuthConfigResponse) {
  vi.mocked(authApi.config).mockResolvedValue(config)

  const wrapper = mountComponent()
  await flushPromises()
  return wrapper
}

/** Mounts with an API that never answers, and lets the page exhaust its retries. */
async function mountWithUnreachableApi() {
  vi.mocked(authApi.config).mockRejectedValue(new Error('unreachable'))
  vi.useFakeTimers()
  try {
    const wrapper = mountComponent()
    await flushPromises()
    await vi.advanceTimersByTimeAsync(10_000)
    await flushPromises()
    return wrapper
  } finally {
    vi.useRealTimers()
  }
}

describe('LoginView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    mockRoute.query = {}
    vi.mocked(authApi.config).mockReset()
    vi.mocked(redirectTo).mockClear()
    routerReplace.mockClear()
  })

  // ── Sign-in methods ───────────────────────────────────────────────────────

  it('has a main landmark and a heading, as the pages of the app do', async () => {
    const wrapper = await mountLogin(passwordConfig)

    expect(wrapper.find('main h1').text()).toBe(en.auth.login)
  })

  it('shows the single sign-on button with the provider name when OIDC is enabled', async () => {
    const wrapper = await mountLogin(oidcConfig)

    const button = wrapper.find('[data-testid="oidc-login"]')
    expect(button.exists()).toBe(true)
    expect(button.text()).toContain('Sign in with Authentik')
  })

  it('hides the password form when only OIDC is enabled', async () => {
    const wrapper = await mountLogin(oidcConfig)

    expect(wrapper.find('form').exists()).toBe(false)
  })

  it('shows the password form and no single sign-on button when OIDC is not configured', async () => {
    const wrapper = await mountLogin(passwordConfig)

    expect(wrapper.find('form').exists()).toBe(true)
    expect(wrapper.find('[data-testid="oidc-login"]').exists()).toBe(false)
  })

  it.each([
    [401, en.auth.invalidCredentials],
    [429, en.auth.tooManyAttempts],
    [500, en.auth.loginFailed],
  ])('says what to do when signing in is refused with %i', async (status, message) => {
    const wrapper = await mountLogin(passwordConfig)
    vi.mocked(authApi.login).mockRejectedValueOnce(new ApiError(status, '/api/auth/login'))

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(wrapper.text()).toContain(message)
  })

  it('offers both methods when the password login is kept alongside OIDC', async () => {
    const wrapper = await mountLogin({ ...oidcConfig, passwordLoginEnabled: true })

    expect(wrapper.find('[data-testid="oidc-login"]').exists()).toBe(true)
    expect(wrapper.find('form').exists()).toBe(true)
  })

  it('reports a configuration problem when the server offers no sign-in method', async () => {
    const wrapper = await mountLogin({
      passwordLoginEnabled: false,
      oidcEnabled: false,
      oidcProviderName: null,
      oidcAutoLogin: false,
    })

    expect(wrapper.text()).toContain('No sign-in method is configured')
  })

  it('keeps trying, then offers a retry, when the API cannot be reached', async () => {
    const wrapper = await mountWithUnreachableApi()

    // One first attempt plus the retries, rather than giving up on the first failure.
    expect(vi.mocked(authApi.config).mock.calls.length).toBeGreaterThan(1)
    expect(wrapper.text()).toContain('Could not reach the API')
    expect(wrapper.text()).not.toContain('No sign-in method is configured')
    expect(wrapper.find('[data-testid="config-retry"]').exists()).toBe(true)
  })

  it('shows the sign-in methods when a retry reaches an API that was still starting', async () => {
    vi.mocked(authApi.config)
      .mockRejectedValueOnce(new Error('unreachable'))
      .mockResolvedValue(passwordConfig)
    vi.useFakeTimers()
    try {
      const wrapper = mountComponent()
      await flushPromises()
      await vi.advanceTimersByTimeAsync(10_000)
      await flushPromises()

      expect(wrapper.find('form').exists()).toBe(true)
      expect(wrapper.text()).not.toContain('Could not reach the API')
    } finally {
      vi.useRealTimers()
    }
  })

  // ── Return URL ────────────────────────────────────────────────────────────

  it('carries the requested page through the sign-in as the return URL', async () => {
    mockRoute.query = { redirect: '/map' }

    const wrapper = await mountLogin(oidcConfig)

    expect(wrapper.find('[data-testid="oidc-login"]').attributes('href')).toBe(
      '/api/auth/oidc/login?returnUrl=%2Fmap',
    )
  })

  it('returns to an app page through the router after a password sign-in', async () => {
    mockRoute.query = { redirect: '/map' }
    vi.mocked(authApi.login).mockResolvedValue({
      username: 'demo',
      expiresAtUtc: '2030-01-01T00:00:00Z',
    })

    const wrapper = await mountLogin(passwordConfig)
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(routerReplace).toHaveBeenCalledWith('/map')
    expect(vi.mocked(redirectTo)).not.toHaveBeenCalled()
  })

  // The API reference is the API's own page, outside the app's routes.
  it('returns to a page the API serves with a full page load after a password sign-in', async () => {
    mockRoute.query = { redirect: '/api/reference/' }
    vi.mocked(authApi.login).mockResolvedValue({
      username: 'demo',
      expiresAtUtc: '2030-01-01T00:00:00Z',
    })

    const wrapper = await mountLogin(passwordConfig)
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(vi.mocked(redirectTo)).toHaveBeenCalledWith('/api/reference/')
    expect(routerReplace).not.toHaveBeenCalled()
  })

  it('ignores an off-site redirect query and falls back to the start page', async () => {
    mockRoute.query = { redirect: '//evil.example.com' }

    const wrapper = await mountLogin(oidcConfig)

    expect(wrapper.find('[data-testid="oidc-login"]').attributes('href')).toBe(
      '/api/auth/oidc/login?returnUrl=%2F',
    )
  })

  // ── Auto-login ────────────────────────────────────────────────────────────

  it('redirects to the provider straight away when auto-login is enabled', async () => {
    await mountLogin({ ...oidcConfig, oidcAutoLogin: true })

    expect(vi.mocked(redirectTo)).toHaveBeenCalledWith('/api/auth/oidc/login?returnUrl=%2F')
  })

  it('does not auto-login right after an explicit logout', async () => {
    mockRoute.query = { loggedOut: '1' }

    const wrapper = await mountLogin({ ...oidcConfig, oidcAutoLogin: true })

    expect(vi.mocked(redirectTo)).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('You have been signed out')
  })

  it('does not auto-login when the provider just rejected the sign-in', async () => {
    mockRoute.query = { error: 'access_denied' }

    await mountLogin({ ...oidcConfig, oidcAutoLogin: true })

    expect(vi.mocked(redirectTo)).not.toHaveBeenCalled()
  })

  it('does not redirect when auto-login is disabled', async () => {
    await mountLogin(oidcConfig)

    expect(vi.mocked(redirectTo)).not.toHaveBeenCalled()
  })

  // ── Errors reported by the API ────────────────────────────────────────────

  it('explains an access_denied bounce from the provider', async () => {
    mockRoute.query = { error: 'access_denied' }

    const wrapper = await mountLogin(oidcConfig)

    expect(wrapper.text()).toContain('This account is not allowed to use GarageStack')
  })

  it('explains a failed single sign-on attempt', async () => {
    mockRoute.query = { error: 'oidc_failed' }

    const wrapper = await mountLogin(oidcConfig)

    expect(wrapper.text()).toContain('Single sign-on failed')
  })

  // The provider's new session would be the one that ends, once the server answers again.
  it('does not leave for the provider while an earlier sign-out cannot be finished', async () => {
    localStorage.setItem('garagestack-logout-pending', '1')
    vi.mocked(authApi.logout).mockRejectedValue(new TypeError('Failed to fetch'))
    const wrapper = await mountLogin(oidcConfig)

    await wrapper.get('[data-testid="oidc-login"]').trigger('click')
    await flushPromises()

    expect(vi.mocked(redirectTo)).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain(en.auth.apiUnreachable)

    vi.mocked(authApi.logout).mockResolvedValue(undefined)
    await wrapper.get('[data-testid="oidc-login"]').trigger('click')
    await flushPromises()

    expect(vi.mocked(redirectTo)).toHaveBeenCalledOnce()
    localStorage.clear()
  })
})
