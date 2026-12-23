import { request, requestJson, send } from '@/services/apiCore'

export type MaintenanceDueStatus = 'unknown' | 'ok' | 'dueSoon' | 'overdue'

export interface MaintenanceItem {
  id: number
  vehicleId: number
  name: string
  notes: string | null
  intervalKm: number | null
  intervalMonths: number | null
  lastServiceDate: string | null
  lastServiceOdometerKm: number | null
  dueStatus: MaintenanceDueStatus
  nextDueDate: string | null
  nextDueOdometerKm: number | null
  daysRemaining: number | null
  kmRemaining: number | null
  createdAt: string
  /**
   * Around when an item due by distance comes due, as "YYYY-MM-DD", at the pace the car was driven
   * lately; null while that cannot be told.
   */
  expectedDueDate: string | null
}

export interface MaintenanceLogEntry {
  id: number
  maintenanceItemId: number
  performedAt: string
  odometerKm: number | null
  notes: string | null
  /** What the service cost, as a plain amount in whatever currency the user keeps; null when not given. */
  cost: number | null
  createdAt: string
}

/** What one service cost, and of which item. */
export interface MaintenanceCost {
  maintenanceItemId: number
  itemName: string
  performedAt: string
  cost: number
}

export interface CreateMaintenanceItemRequest {
  name: string
  notes?: string | null
  intervalKm?: number | null
  intervalMonths?: number | null
  lastServiceDate?: string | null
  lastServiceOdometerKm?: number | null
}

export interface UpdateMaintenanceItemRequest {
  name: string
  notes?: string | null
  intervalKm?: number | null
  intervalMonths?: number | null
}

export interface LogMaintenanceServiceRequest {
  performedAt: string
  odometerKm?: number | null
  notes?: string | null
  cost?: number | null
}

export interface LogMaintenanceServiceResponse {
  item: MaintenanceItem
  logEntry: MaintenanceLogEntry
}

export const maintenanceApi = {
  list: (vin: string) => request<MaintenanceItem[]>(`/api/vehicles/${vin}/maintenance`),
  create: (vin: string, body: CreateMaintenanceItemRequest) =>
    requestJson<MaintenanceItem>(`/api/vehicles/${vin}/maintenance`, 'POST', body),
  update: (vin: string, id: number, body: UpdateMaintenanceItemRequest) =>
    requestJson<MaintenanceItem>(`/api/vehicles/${vin}/maintenance/${id}`, 'PUT', body),
  delete: (vin: string, id: number) => send(`/api/vehicles/${vin}/maintenance/${id}`, 'DELETE'),
  listLog: (vin: string, id: number) =>
    request<MaintenanceLogEntry[]>(`/api/vehicles/${vin}/maintenance/${id}/log`),
  logService: (vin: string, id: number, body: LogMaintenanceServiceRequest) =>
    requestJson<LogMaintenanceServiceResponse>(
      `/api/vehicles/${vin}/maintenance/${id}/log`,
      'POST',
      body,
    ),
  deleteLogEntry: (vin: string, id: number, logId: number) =>
    send(`/api/vehicles/${vin}/maintenance/${id}/log/${logId}`, 'DELETE'),
  listCosts: (vin: string) => request<MaintenanceCost[]>(`/api/vehicles/${vin}/maintenance/costs`),
}
