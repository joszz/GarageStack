import { request, requestJson, send } from '@/services/apiCore'

/** Something to do for the car on a day, in the driver's own words. */
export interface Reminder {
  id: number
  name: string
  notes: string | null
  /** The day it is for, as "YYYY-MM-DD". */
  dueOn: string
  /** Comes back this many months later once it is done; null for one that does not. */
  repeatMonths: number | null
}

export type ReminderRequest = Omit<Reminder, 'id'>

export const reminderApi = {
  list: (vin: string) => request<Reminder[]>(`/api/vehicles/${vin}/reminders`),
  create: (vin: string, body: ReminderRequest) =>
    requestJson<Reminder>(`/api/vehicles/${vin}/reminders`, 'POST', body),
  update: (vin: string, id: number, body: ReminderRequest) =>
    requestJson<Reminder>(`/api/vehicles/${vin}/reminders/${id}`, 'PUT', body),
  delete: (vin: string, id: number) => send(`/api/vehicles/${vin}/reminders/${id}`, 'DELETE'),
  /** Ticks it off. `next` is the reminder on its next day, or null when it is gone. */
  done: (vin: string, id: number) =>
    requestJson<{ next: Reminder | null }>(`/api/vehicles/${vin}/reminders/${id}/done`, 'POST', {}),
}
