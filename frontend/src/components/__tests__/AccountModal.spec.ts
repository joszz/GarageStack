import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reactive } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import AccountModal from '../AccountModal.vue'
import AvatarColorPicker from '../AvatarColorPicker.vue'
import { DetailModalStub } from './stubs'
import { useSettingsDialog } from '@/composables/useSettingsDialog'
import type { AuthNotice, SignInMethod } from '@/services/authApi'
import { AUTHENTICATION_URL } from '@/utils/projectLinks'

interface AuthState {
  username: string
  expiresAtUtc: string
  signInMethod: SignInMethod | null
  providerName: string | null
  notices: AuthNotice[]
  verifySession: () => Promise<void>
  signOutOtherDevices: () => Promise<void>
}

const auth = vi.hoisted(() => ({ state: null as AuthState | null }))
const connection = vi.hoisted(() => ({ value: null as { reachable: boolean } | null }))

vi.mock('@/stores/auth', () => ({ useAuthStore: () => auth.state }))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => connection.value }))

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

function mountModal(open = true) {
  return mount(AccountModal, {
    props: { open },
    global: {
      plugins: [i18n],
      stubs: { DetailModal: DetailModalStub, FontAwesomeIcon: true },
    },
  })
}

type Wrapper = ReturnType<typeof mountModal>

function row(wrapper: Wrapper, label: string) {
  return wrapper.findAll('.detail-list__item').find((r) => r.text().includes(label))
}

function button(wrapper: Wrapper, text: string) {
  return wrapper.findAll('button').find((b) => b.text().includes(text))!
}

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
  auth.state = reactive<AuthState>({
    username: 'Jane Doe',
    expiresAtUtc: '2026-12-07T12:00:00Z',
    signInMethod: 'password',
    providerName: null,
    notices: [],
    verifySession: vi.fn<() => Promise<void>>().mockResolvedValue(),
    signOutOtherDevices: vi.fn<() => Promise<void>>().mockResolvedValue(),
  })
  connection.value = reactive({ reachable: true })
})

afterEach(() => {
  useSettingsDialog().close()
  vi.useRealTimers()
})

describe('AccountModal', () => {
  it('shows who is signed in, how, and until when', () => {
    const wrapper = mountModal()

    expect(wrapper.get('.account-summary').text()).toContain('Jane Doe')
    expect(wrapper.get('.account-summary .user-avatar').text()).toBe('JD')
    expect(row(wrapper, 'account.signInMethod')?.text()).toContain('account.methodPassword')
    expect(row(wrapper, 'account.sessionEnds')?.text()).toContain('2026')
  })

  it('names the identity provider for a single sign-on session, or says single sign-on', async () => {
    auth.state!.signInMethod = 'oidc'
    auth.state!.providerName = 'Authentik'
    const wrapper = mountModal()
    expect(row(wrapper, 'account.signInMethod')?.text()).toContain('Authentik')

    auth.state!.providerName = null
    await flushPromises()
    expect(row(wrapper, 'account.signInMethod')?.text()).toContain('account.methodProvider')
  })

  it('asks the server again how the session signed in, each time it opens', async () => {
    const wrapper = mountModal(false)
    expect(auth.state!.verifySession).not.toHaveBeenCalled()

    await wrapper.setProps({ open: true })

    expect(auth.state!.verifySession).toHaveBeenCalledOnce()
  })

  it('signs out the other devices on a second tap only, and says so', async () => {
    const wrapper = mountModal()

    await button(wrapper, 'account.signOutOthers').trigger('click')
    expect(auth.state!.signOutOtherDevices).not.toHaveBeenCalled()

    await button(wrapper, 'account.confirmSignOutOthers').trigger('click')
    await flushPromises()

    expect(auth.state!.signOutOtherDevices).toHaveBeenCalledOnce()
    expect(wrapper.get('[role=status]').text()).toBe('account.othersSignedOut')
  })

  it('says when the other devices could not be signed out', async () => {
    vi.mocked(auth.state!.signOutOtherDevices).mockRejectedValue(new Error('offline'))
    const wrapper = mountModal()

    await button(wrapper, 'account.signOutOthers').trigger('click')
    await button(wrapper, 'account.confirmSignOutOthers').trigger('click')
    await flushPromises()

    const status = wrapper.get('[role=status]')
    expect(status.text()).toBe('account.signOutOthersFailed')
    expect(status.classes()).toContain('text-danger')
  })

  it('explains each weakness in how sign-in is set up, with the guide', () => {
    auth.state!.notices = ['sharedMgPassword', 'oidcOpenAccess']
    const wrapper = mountModal()

    expect(wrapper.findAll('.account-notice').map((n) => n.text())).toEqual([
      'account.notices.sharedMgPassword',
      'account.notices.oidcOpenAccess',
    ])
    expect(wrapper.get(`a[href="${AUTHENTICATION_URL}"]`).attributes('target')).toBe('_blank')
  })

  it('leaves the security section out when sign-in is set up well', () => {
    expect(mountModal().text()).not.toContain('account.securitySection')
  })

  it("holds the avatar's colour picker, for the account's name", () => {
    const picker = mountModal().findComponent(AvatarColorPicker)

    expect(picker.exists()).toBe(true)
    expect(picker.props('name')).toBe('Jane Doe')
  })

  // Side by side at the end: every other device in red, as it reaches further, then this one.
  it('ends with Sign out other devices in red beside Log out in orange', () => {
    const buttons = mountModal().findAll('button')
    const [others, logout] = buttons.slice(-2)

    expect(others!.text()).toContain('account.signOutOthers')
    expect(others!.classes()).toContain('btn-danger')
    expect(logout!.text()).toContain('auth.logout')
    expect(logout!.classes()).toContain('btn-warning')
  })

  it('opens the settings on the tokens and calendar feeds, closing itself', async () => {
    const wrapper = mountModal()

    await button(wrapper, 'account.manageAccess').trigger('click')

    expect(wrapper.emitted('close')).toHaveLength(1)
    const dialog = useSettingsDialog()
    expect(dialog.isOpen.value).toBe(true)
    expect(dialog.tab.value).toBe('data')
  })

  it('leaves out what needs the server while there is none', () => {
    connection.value!.reachable = false
    const wrapper = mountModal()

    expect(wrapper.text()).not.toContain('account.signOutOthers')
    expect(wrapper.text()).not.toContain('account.manageAccess')
    expect(auth.state!.verifySession).not.toHaveBeenCalled()
    // Logging out works without it: the session ends on this device either way.
    expect(button(wrapper, 'auth.logout').exists()).toBe(true)
  })

  it('hands Log out to the app, which stops live updates first', async () => {
    const wrapper = mountModal()

    await button(wrapper, 'auth.logout').trigger('click')

    expect(wrapper.emitted('logout')).toHaveLength(1)
  })
})
