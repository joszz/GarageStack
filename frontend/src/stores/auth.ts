import { computed, onScopeDispose, ref } from 'vue'
import { defineStore } from 'pinia'
import {
  authApi,
  type AuthConfigResponse,
  type AuthNotice,
  type SignInMethod,
} from '@/services/authApi'
import { ApiError, STARTUP_REQUEST_TIMEOUT_MS } from '@/services/apiCore'
import { forgetLastVin } from '@/utils/lastVin'
import { forgetLastKnownState } from '@/utils/lastKnownState'
import { forgetQueuedPositions } from '@/utils/phoneGps'
import { forgetCaches } from '@/utils/cacheStorage'
import { MAP_TILE_CACHE } from '@/utils/rasterTiles'
import { BASEMAP_CACHE } from '@/utils/vectorTiles'
import { SAVED_API_CACHE } from '@/utils/savedApi'

const AUTH_USERNAME_KEY = 'garagestack-auth-username'
const AUTH_EXPIRES_KEY = 'garagestack-auth-expires'

// Set while the server has yet to hear of a sign-out made without a connection: its session cookie
// is out of the page's reach, and would otherwise sign the user back in once the server answers.
const LOGOUT_PENDING_KEY = 'garagestack-logout-pending'

export const useAuthStore = defineStore('auth', () => {
  const username = ref<string>(localStorage.getItem(AUTH_USERNAME_KEY) ?? '')
  const expiresAtUtc = ref<string>(localStorage.getItem(AUTH_EXPIRES_KEY) ?? '')

  const now = ref(Date.now())
  const clockInterval = setInterval(() => {
    now.value = Date.now()
  }, 60_000)
  onScopeDispose(() => clearInterval(clockInterval))

  // What /api/auth/me says about the session beyond its name, for the account dialog. Not kept in
  // storage: the dialog asks again whenever it opens, which also covers a sign-in made on this page.
  const signInMethod = ref<SignInMethod | null>(null)
  const providerName = ref<string | null>(null)
  const notices = ref<AuthNotice[]>([])

  const isAuthenticated = computed(
    () =>
      !!username.value &&
      !!expiresAtUtc.value &&
      new Date(expiresAtUtc.value).getTime() > now.value,
  )

  // Which sign-in methods the server offers. Only the server knows: whether OIDC is configured
  // comes from the container's environment, not from the build.
  const config = ref<AuthConfigResponse | null>(null)
  let _configPromise: Promise<AuthConfigResponse | null> | null = null

  // Cached promise so the server round-trip happens exactly once per page load.
  // The router guard awaits this before deciding whether to allow or redirect.
  let _verifyPromise: Promise<void> | null = null

  // Bumped at the start of login()/verifySession(). Each call captures its own value
  // and only applies its result if it's still the latest call by the time it settles,
  // so a stale verifySession() can't clobber state set by a newer login() (or vice versa).
  let _generation = 0

  function persistSession(user: string, expires: string) {
    username.value = user
    expiresAtUtc.value = expires
    localStorage.setItem(AUTH_USERNAME_KEY, user)
    localStorage.setItem(AUTH_EXPIRES_KEY, expires)
  }

  function clearSession() {
    username.value = ''
    expiresAtUtc.value = ''
    signInMethod.value = null
    providerName.value = null
    notices.value = []
    localStorage.removeItem(AUTH_USERNAME_KEY)
    localStorage.removeItem(AUTH_EXPIRES_KEY)
    forgetLastVin()
    forgetLastKnownState()
    forgetQueuedPositions()
    void forgetCaches(MAP_TILE_CACHE, BASEMAP_CACHE, SAVED_API_CACHE)
  }

  // The sign-out on its way to the server, so a new sign-in waits for it: arriving after one, it
  // would end the new session instead.
  let _ending: Promise<boolean> | null = null

  /** Ends the session a sign-out left on the server, if there is one: true once none is left. */
  function finishLogout(): Promise<boolean> {
    if (localStorage.getItem(LOGOUT_PENDING_KEY) === null) return Promise.resolve(true)
    _ending ??= endSession().finally(() => {
      _ending = null
    })
    return _ending
  }

  async function endSession(): Promise<boolean> {
    try {
      await authApi.logout()
    } catch (error) {
      // Refused as signed out already is as good; a server that cannot be reached is told later.
      if (!(error instanceof ApiError) || error.status !== 401) return false
    }
    localStorage.removeItem(LOGOUT_PENDING_KEY)
    return true
  }

  async function verifySession(): Promise<void> {
    if (localStorage.getItem(LOGOUT_PENDING_KEY) !== null) {
      // Signed out as far as the user is concerned; tried again on the next navigation if need be.
      if (!(await finishLogout())) _verifyPromise = null
      return
    }
    const generation = ++_generation
    try {
      // A session held in storage is not kept waiting on a connection that never answers (one
      // bar of signal in a car park): past the limit it counts as no connection, below.
      const result = await authApi.me(
        isAuthenticated.value ? AbortSignal.timeout(STARTUP_REQUEST_TIMEOUT_MS) : undefined,
      )
      if (generation !== _generation) return
      // Only treat the session as authenticated once we have an expiry to go with the
      // username, otherwise isAuthenticated would stay false while username looked set.
      if (result.expiresAtUtc) {
        persistSession(result.username, result.expiresAtUtc)
        signInMethod.value = result.signInMethod
        providerName.value = result.providerName
        notices.value = result.notices
      }
    } catch (error) {
      if (generation !== _generation) return
      // Only the server refusing the session ends it. Without a connection, or with the server
      // down, the session held in storage stands, so the car can still be shown as last loaded;
      // the next request the server refuses signs out as before. Asked again on the next
      // navigation.
      if (error instanceof ApiError && error.status < 500) clearSession()
      else _verifyPromise = null
    }
  }

  function ensureVerified(): Promise<void> {
    _verifyPromise ??= verifySession()
    return _verifyPromise
  }

  async function loadConfig(): Promise<AuthConfigResponse | null> {
    try {
      config.value = await authApi.config()
    } catch {
      // The API may simply not be up yet (a container restart, a cold stack). Drop the cached
      // attempt so the next caller asks again, instead of holding a failure for the life of the
      // page and leaving the login form with nothing to show.
      config.value = null
      _configPromise = null
    }
    return config.value
  }

  function ensureConfig(): Promise<AuthConfigResponse | null> {
    _configPromise ??= loadConfig()
    return _configPromise
  }

  async function login(usernameInput: string, password: string, rememberMe = false) {
    const generation = ++_generation
    // The old session first: its cookie gives way to the new one, and nothing could end it after.
    await finishLogout()
    const result = await authApi.login(usernameInput, password, rememberMe)
    localStorage.removeItem(LOGOUT_PENDING_KEY)
    if (generation !== _generation) return
    persistSession(result.username, result.expiresAtUtc)
    // Fresh login: reset the verify cache so next guard check reflects the new session.
    _verifyPromise = Promise.resolve()
  }

  /** Signs out the account's other devices; this session stays, until the same moment as before. */
  async function signOutOtherDevices(): Promise<void> {
    await authApi.signOutOthers()
  }

  /**
   * Signs out here at once, and on the server now or, without a connection, as soon as there is
   * one. `whileSignedIn` is what still needs the session on the server, before it ends.
   */
  async function logout(whileSignedIn?: () => Promise<void>) {
    localStorage.setItem(LOGOUT_PENDING_KEY, '1')
    // Nothing to ask the server about on the way to the login page.
    _verifyPromise = Promise.resolve()
    clearSession()
    await whileSignedIn?.()
    if (await finishLogout()) _verifyPromise = null
  }

  return {
    username,
    expiresAtUtc,
    signInMethod,
    providerName,
    notices,
    config,
    isAuthenticated,
    login,
    logout,
    finishLogout,
    signOutOtherDevices,
    verifySession,
    ensureVerified,
    ensureConfig,
  }
})
