import type { Reminder } from '@/services/reminderApi'

/** The yearly insurance renewal as the API returns it, shared by the reminder specs. Not a spec itself. */
export function reminder(overrides: Partial<Reminder> = {}): Reminder {
  return {
    id: 1,
    name: 'Renew the insurance',
    notes: null,
    dueOn: '2027-03-01',
    repeatMonths: 12,
    ...overrides,
  }
}
