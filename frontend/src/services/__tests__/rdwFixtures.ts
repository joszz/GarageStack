import type { RdwInfo, RdwRecall } from '@/services/rdwApi'

/** An open, serious recall as the API returns it, shared by the registration specs. Not a spec itself. */
export function recall(overrides: Partial<RdwRecall> = {}): RdwRecall {
  return {
    code: 'MGP230061',
    open: true,
    defect: 'De aardingskabel van de hoogvoltkachel is mogelijk niet goed vastgezet.',
    risk: 'De isolatiebekleding kan vlam vatten.',
    repair: 'De dealer zet de aardingskabel vast.',
    severity: 'ERN',
    firstSeenAt: '2026-10-16T08:00:00Z',
    ...overrides,
  }
}

/** A car with its APK due in three weeks and one open recall. */
export function rdwInfo(overrides: Partial<RdwInfo> = {}): RdwInfo {
  return {
    found: true,
    make: 'MG',
    model: 'MG EHS PLUG-IN HYBRID',
    apkExpiresOn: '2026-11-09',
    apkDaysLeft: 21,
    wamInsured: true,
    openRecallIndicator: true,
    recalls: [recall()],
    fetchedAt: '2026-10-19T06:00:00Z',
    lastError: null,
    ...overrides,
  }
}
