import { buildQuery, request, send } from '@/services/apiCore'

export interface AppNotification {
  id: number
  title: string
  body: string
  createdAt: string
  isArchived: boolean
  category: string | null
  /** The car it is about; null for one about the account or the deployment. */
  vehicleId?: number | null
}

export const notificationsApi = {
  list: () => request<AppNotification[]>('/api/notifications'),
  archive: (id: number) => send(`/api/notifications/${id}/archive`, 'PATCH'),
  /** Every notification, or with `vehicleId` that car's and those about no car. */
  archiveAll: (vehicleId?: number) =>
    send(`/api/notifications/archive-all${buildQuery({ vehicleId })}`, 'PATCH'),
  delete: (id: number) => send(`/api/notifications/${id}`, 'DELETE'),
  /** Every notification, or with `vehicleId` that car's and those about no car. */
  deleteAll: (vehicleId?: number) =>
    send(`/api/notifications${buildQuery({ vehicleId })}`, 'DELETE'),
}
