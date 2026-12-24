import { apiUrl, request, requestJson, send, SIGN_OUT_REQUEST_TIMEOUT_MS } from '@/services/apiCore'

export interface LoginResponse {
  username: string
  expiresAtUtc: string
}

/** How a session signed in: the password login, an identity provider, or (a script) an API token. */
export type SignInMethod = 'password' | 'oidc' | 'token'

/** A weakness in how sign-in is set up, which the account dialog explains. */
export type AuthNotice = 'sharedMgPassword' | 'oidcOpenAccess' | 'passwordLoginAlongsideOidc'

export interface MeResponse {
  username: string
  expiresAtUtc: string | null
  signInMethod: SignInMethod
  /** The identity provider's name, for a provider sign-in only. */
  providerName: string | null
  notices: AuthNotice[]
}

export interface AuthConfigResponse {
  passwordLoginEnabled: boolean
  oidcEnabled: boolean
  oidcProviderName: string | null
  oidcAutoLogin: boolean
}

export const authApi = {
  config: () => request<AuthConfigResponse>('/api/auth/config'),
  login: (username: string, password: string, rememberMe = false) =>
    requestJson<LoginResponse>('/api/auth/login', 'POST', { username, password, rememberMe }),
  logout: () =>
    send('/api/auth/logout', 'POST', undefined, {
      signal: AbortSignal.timeout(SIGN_OUT_REQUEST_TIMEOUT_MS),
    }),
  me: (signal?: AbortSignal) => request<MeResponse>('/api/auth/me', { signal }),
  /** Signs out every other session of the account; this one stays signed in. */
  signOutOthers: () => send('/api/auth/sessions/sign-out-others', 'POST'),
}

/**
 * URL that starts the OpenID Connect sign-in. The browser has to navigate here rather than
 * fetch it: the endpoint answers with a redirect to the identity provider, which takes over the
 * page and eventually redirects back to `returnUrl`.
 */
export function oidcLoginUrl(returnUrl: string): string {
  return apiUrl(`/api/auth/oidc/login?returnUrl=${encodeURIComponent(returnUrl)}`)
}
