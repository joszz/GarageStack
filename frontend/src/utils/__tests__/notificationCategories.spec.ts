import { describe, it, expect } from 'vitest'
import {
  isCategoryShown,
  isPerCarCategory,
  notificationCategoryId,
  notificationCategoryIdsFor,
  NOTIFICATION_CATEGORY_IDS,
  shownForCar,
  tidyVehicleExclusions,
  vehicleExclusionsOf,
} from '@/utils/notificationCategories'

describe('notificationCategoryId', () => {
  it('returns null for a null category', () => {
    expect(notificationCategoryId(null)).toBeNull()
  })

  it('returns null for an unrecognised category', () => {
    expect(notificationCategoryId('some-future-category')).toBeNull()
  })

  it('groups any maintenance-<id> category under "maintenance"', () => {
    expect(notificationCategoryId('maintenance-42')).toBe('maintenance')
    expect(notificationCategoryId('maintenance-oil-change')).toBe('maintenance')
  })

  it('groups the RDW categories, which carry a recall code or an APK date, under "rdw"', () => {
    expect(notificationCategoryId('rdw-recall-MGP230061')).toBe('rdw')
    expect(notificationCategoryId('rdw-apk-due-30-20261108')).toBe('rdw')
    expect(notificationCategoryId('rdw-uninsured')).toBe('rdw')
  })

  it('groups the reminders under "reminder", whatever their day', () => {
    expect(notificationCategoryId('reminder-ahead-3-20270301')).toBe('reminder')
    expect(notificationCategoryId('reminder-due-3-20270301')).toBe('reminder')
  })

  it('groups the two tyre reminders under "tyre-season"', () => {
    expect(notificationCategoryId('tyre-season-winter')).toBe('tyre-season')
    expect(notificationCategoryId('tyre-season-summer')).toBe('tyre-season')
  })

  it('groups the climate run categories under "climate-run"', () => {
    expect(notificationCategoryId('climate-run-failed')).toBe('climate-run')
    expect(notificationCategoryId('climate-schedule')).toBe('climate-schedule')
  })

  it('tells the notice ahead of a climate schedule from the ones about its run', () => {
    expect(notificationCategoryId('climate-schedule-soon-4-20261009T0530')).toBe(
      'climate-schedule-soon',
    )
    expect(notificationCategoryId('climate-schedule-started')).toBe('climate-schedule')
  })

  it.each(NOTIFICATION_CATEGORY_IDS.filter((id) => id !== 'maintenance'))(
    'maps the fixed backend category "%s" to itself',
    (id) => {
      expect(notificationCategoryId(id)).toBe(id)
    },
  )
})

describe('notificationCategoryIdsFor', () => {
  it('drops the plug-in only categories for a plain hybrid, keeping the order of the rest', () => {
    expect(notificationCategoryIdsFor('hev')).toEqual(
      NOTIFICATION_CATEGORY_IDS.filter(
        (id) =>
          ![
            'low-ev',
            'charging-complete',
            'charging-interrupted',
            'not-plugged-in',
            'charge-for-departure',
          ].includes(id),
      ),
    )
  })

  it.each(['hev', 'phev', 'bev', 'unknown'] as const)(
    'offers MG app messages for %s, since every drivetrain has the app',
    (type) => {
      expect(notificationCategoryIdsFor(type)).toContain('vehicle-message')
    },
  )

  it('drops low fuel for a BEV, keeping the order of the rest', () => {
    expect(notificationCategoryIdsFor('bev')).toEqual(
      NOTIFICATION_CATEGORY_IDS.filter((id) => id !== 'low-fuel'),
    )
  })

  it.each(['phev', 'unknown'] as const)('offers every category for %s', (type) => {
    expect(notificationCategoryIdsFor(type)).toEqual([...NOTIFICATION_CATEGORY_IDS])
  })
})

describe('isCategoryShown', () => {
  it('shows an opt-in type only once switched on, and any other until switched off', () => {
    expect(isCategoryShown('weekly-summary', [], [])).toBe(false)
    expect(isCategoryShown('weekly-summary', [], ['weekly-summary'])).toBe(true)
    expect(isCategoryShown('engine-start', [], [])).toBe(true)
    expect(isCategoryShown('engine-start', ['engine-start'], [])).toBe(false)
    expect(isCategoryShown(null, ['engine-start'], [])).toBe(true)
  })

  // The same rule as the server's NotificationCategories.IsWanted: either list keeps a type out.
  it('leaves out a type switched off for the car, and only for that car', () => {
    expect(isCategoryShown('doors-open-parked', [], [], ['doors-open-parked'])).toBe(false)
    expect(isCategoryShown('doors-open-parked', [], [], [])).toBe(true)
    expect(isCategoryShown('doors-open-parked', [], [], ['low-tyre'])).toBe(true)
    expect(isCategoryShown('low-tyre', [], [], ['doors-open-parked'])).toBe(true)
  })

  it('keeps a type out when the device has it off, whatever the car says', () => {
    expect(isCategoryShown('engine-start', ['engine-start'], [], [])).toBe(false)
    expect(isCategoryShown('engine-start', ['engine-start'], [], ['engine-start'])).toBe(false)
  })

  it('lets a car switch a summary off once the device has asked for it', () => {
    expect(isCategoryShown('weekly-summary', [], ['weekly-summary'], [])).toBe(true)
    expect(isCategoryShown('weekly-summary', [], ['weekly-summary'], ['weekly-summary'])).toBe(
      false,
    )
    expect(isCategoryShown('weekly-summary', [], [], [])).toBe(false)
  })

  it('shows a notification without a type whatever a car has off', () => {
    expect(isCategoryShown(null, [], [], ['engine-start'])).toBe(true)
  })
})

describe('isPerCarCategory', () => {
  // The MG sign-in failing is about the account: the Worker sends it without a car.
  it('is false only for the types the Worker sends without naming a car', () => {
    expect(NOTIFICATION_CATEGORY_IDS.filter((id) => !isPerCarCategory(id))).toEqual([
      'gateway-login',
    ])
  })
})

describe('vehicleExclusionsOf', () => {
  const byVehicle = { '7': ['low-tyre'], '9': ['engine-start', 'maintenance'] }

  it('returns the types switched off for that car', () => {
    expect(vehicleExclusionsOf(byVehicle, 9)).toEqual(['engine-start', 'maintenance'])
  })

  it('returns none for a car the device never chose for', () => {
    expect(vehicleExclusionsOf(byVehicle, 8)).toEqual([])
  })

  // A notification about no car (the MG sign-in failing) answers to the device's own list alone.
  it.each([null, undefined])('returns none for a notification without a car (%s)', (vehicleId) => {
    expect(vehicleExclusionsOf(byVehicle, vehicleId)).toEqual([])
  })
})

describe('tidyVehicleExclusions', () => {
  const none = { exclusions: [], inclusions: [], byVehicle: {} }

  it("folds the last car's own list into the device's when the second car leaves", () => {
    const tidied = tidyVehicleExclusions(
      {
        exclusions: ['low-tyre'],
        inclusions: [],
        byVehicle: { '1': ['doors-open-parked', 'low-tyre'], '2': ['engine-start'] },
      },
      [1],
    )

    expect(tidied).toEqual({
      exclusions: ['low-tyre', 'doors-open-parked'],
      inclusions: [],
      byVehicle: {},
    })
  })

  it('turns an opt-in type off for the last car into one no longer switched on', () => {
    const tidied = tidyVehicleExclusions(
      {
        exclusions: [],
        inclusions: ['weekly-summary', 'monthly-summary'],
        byVehicle: { '1': ['weekly-summary'] },
      },
      [1],
    )

    expect(tidied).toEqual({ exclusions: [], inclusions: ['monthly-summary'], byVehicle: {} })
  })

  it('drops the per-car lists of a single car that has none of its own left', () => {
    expect(tidyVehicleExclusions({ ...none, byVehicle: { '2': ['engine-start'] } }, [1])).toEqual(
      none,
    )
  })

  it('prunes the lists of cars no longer on the account while several are left', () => {
    const tidied = tidyVehicleExclusions(
      { ...none, byVehicle: { '1': ['low-tyre'], '2': ['engine-start'], '3': ['low-fuel'] } },
      [1, 3],
    )

    expect(tidied).toEqual({ ...none, byVehicle: { '1': ['low-tyre'], '3': ['low-fuel'] } })
  })

  it('changes nothing when the lists already fit the cars, or before the cars are known', () => {
    const fitting = { exclusions: ['low-tyre'], inclusions: [], byVehicle: { '1': ['low-fuel'] } }

    expect(tidyVehicleExclusions(fitting, [1, 2])).toBeNull()
    expect(tidyVehicleExclusions({ ...fitting, byVehicle: {} }, [1])).toBeNull()
    expect(tidyVehicleExclusions(fitting, [])).toBeNull()
  })

  it('leaves a one-car account showing exactly what applies to its car', () => {
    const before = {
      exclusions: [],
      inclusions: [],
      byVehicle: { '7': ['doors-open-parked'] },
    }
    const tidied = tidyVehicleExclusions(before, [7])!

    for (const id of NOTIFICATION_CATEGORY_IDS)
      expect(isCategoryShown(id, tidied.exclusions, tidied.inclusions)).toBe(
        isCategoryShown(id, before.exclusions, before.inclusions, before.byVehicle['7']),
      )
  })
})

describe('shownForCar', () => {
  it("shows a car's own notifications and those about no car, and every one without a filter", () => {
    expect(shownForCar({ vehicleId: 1 }, 1)).toBe(true)
    expect(shownForCar({ vehicleId: null }, 1)).toBe(true)
    expect(shownForCar({}, 1)).toBe(true)
    expect(shownForCar({ vehicleId: 2 }, 1)).toBe(false)
    expect(shownForCar({ vehicleId: 2 }, null)).toBe(true)
  })
})
