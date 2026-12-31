import { request, requestJson, send } from '@/services/apiCore'

/** As the API's ApiTokenLimits.NameMaxLength. */
export const API_TOKEN_NAME_MAX_LENGTH = 100

/** What a token may do: read, or read and send commands to the car. */
export type ApiTokenScope = 'read' | 'commands'

/** An API token as the list shows it: never the token itself, only how it starts. */
export interface ApiToken {
  id: number
  name: string
  /** The token's first characters, "gs_" and six more. */
  prefix: string
  createdAt: string
  lastUsedAt: string | null
  scope: ApiTokenScope
  /** When it stops working, or null for one that works until revoked. */
  expiresAt: string | null
}

/** A token just made: `token` is shown this once and never again. */
export interface CreatedApiToken {
  details: ApiToken
  token: string
}

/** What to make: a token that sends commands has to end, after 365 days at most. */
export interface NewApiToken {
  name: string
  scope: ApiTokenScope
  expiresInDays?: number
}

/** What the deployment offers besides reading. */
export interface ApiTokenOptions {
  /** The API reference page (API_REFERENCE_ENABLED). */
  referenceEnabled: boolean
  /** Tokens that send commands (API_TOKEN_COMMANDS_ENABLED). */
  commandsEnabled: boolean
}

export const apiTokensApi = {
  list: () => request<ApiToken[]>('/api/tokens'),
  create: (token: NewApiToken) => requestJson<CreatedApiToken>('/api/tokens', 'POST', token),
  revoke: (id: number) => send(`/api/tokens/${id}`, 'DELETE'),
  options: () => request<ApiTokenOptions>('/api/tokens/options'),
}
