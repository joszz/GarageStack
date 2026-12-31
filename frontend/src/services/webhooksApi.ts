import { request, requestJson, send } from '@/services/apiCore'

/** As the API's WebhookLimits. */
export const WEBHOOK_NAME_MAX_LENGTH = 100
export const WEBHOOK_URL_MAX_LENGTH = 2000

/** How the last try to reach a webhook went. */
export interface WebhookDelivery {
  at: string
  delivered: boolean
  /** What the address answered; null when it did not answer in time or could not be reached. */
  statusCode: number | null
}

/** What someone enters: where notifications go, and which. */
export interface WebhookInput {
  name: string
  url: string
  /** The notification types it gets; empty for every type, those of a later version included. */
  categories: string[]
}

export interface Webhook extends WebhookInput {
  id: number
  createdAt: string
  lastDelivery: WebhookDelivery | null
}

/** A webhook just added: `secret` is shown this once and never again. */
export interface CreatedWebhook {
  webhook: Webhook
  secret: string
}

export const webhooksApi = {
  list: () => request<Webhook[]>('/api/webhooks'),
  add: (input: WebhookInput) => requestJson<CreatedWebhook>('/api/webhooks', 'POST', input),
  change: (id: number, input: WebhookInput) =>
    requestJson<Webhook>(`/api/webhooks/${id}`, 'PUT', input),
  remove: (id: number) => send(`/api/webhooks/${id}`, 'DELETE'),
  test: (id: number) => requestJson<Webhook>(`/api/webhooks/${id}/test`, 'POST', {}),
}
