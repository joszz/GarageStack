import { describe, it, expect } from 'vitest'
import {
  chargeEndPercent,
  chargerPowerKw,
  chargingPowerKw,
  addCounterOverDistance,
  counterOverDistance,
  counterScale,
  dailyCounterTotal,
  efficiency,
  energyUnit,
  hvBatteryReading,
  litres,
  litresPer100Km,
  scaledCounter,
  todaysEnergyKwh,
  whPerKm,
  type TodayStat,
} from '@/utils/energy'
import type { TelemetrySnapshot } from '@/services/vehicleApi'
import { localDateKey } from '@/utils/dates'

type HvFields = Pick<TelemetrySnapshot, 'evSocPercent' | 'hvSocKwh' | 'hvTotalCapacityKwh'>

function hv(fields: Partial<HvFields>): HvFields {
  return { evSocPercent: null, hvSocKwh: null, hvTotalCapacityKwh: null, ...fields }
}

describe('energyUnit', () => {
  it('reads the counters as fuel only on a plain hybrid', () => {
    expect(energyUnit('hev')).toBe('litres')
    expect(energyUnit('phev')).toBe('kwh')
    expect(energyUnit('bev')).toBe('kwh')
    expect(energyUnit('unknown')).toBe('kwh')
  })
})

describe('counterScale', () => {
  // Issue #570: a plug-in hybrid with a pack of about 23 kWh counted a day that emptied it once as
  // 68.8 "kWh", on MG's nominal 72.5 kWh pack.
  it("rescales a plug-in hybrid's counters from the reported pack to the configured one", () => {
    const scale = counterScale('phev', 23, 72.5)
    expect(scale.unit).toBe('kwh')
    expect(scaledCounter(68.8, scale)).toBeCloseTo(21.83, 2)
  })

  it("reads no kWh off a plug-in hybrid's counters without a configured pack", () => {
    expect(scaledCounter(68.8, counterScale('phev', null, 72.5))).toBeNull()
    expect(scaledCounter(68.8, counterScale('unknown', null, 72.5))).toBeNull()
  })

  it('needs the reported pack to rescale against', () => {
    expect(counterScale('phev', 23, null).factor).toBeNull()
    expect(counterScale('phev', 23, 0).factor).toBeNull()
  })

  // The gateway already put a BEV it knows on its real pack.
  it("takes a BEV's counters as the gateway sends them", () => {
    expect(counterScale('bev', null, 64)).toEqual({ unit: 'kwh', factor: 1 })
    expect(counterScale('bev', 64, 64).factor).toBe(1)
  })

  // A plain hybrid's counters hold fuel, whatever its traction battery is set to.
  it("leaves a hybrid's fuel counters alone", () => {
    expect(counterScale('hev', 1.83, 72.5)).toEqual({ unit: 'litres', factor: 1 })
  })

  it('passes a missing reading through', () => {
    expect(scaledCounter(null, counterScale('bev', null, 64))).toBeNull()
  })
})

type TodayFields = Pick<
  TelemetrySnapshot,
  | 'powerUsageOfDay'
  | 'powerUsageOfDayCalculated'
  | 'powerUsageSinceLastCharge'
  | 'powerUsageSinceLastChargeCalculated'
  | 'isCharging'
  | 'chargingLastEndAt'
>

function today(fields: Partial<TodayFields>): TodayFields {
  return {
    powerUsageOfDay: null,
    powerUsageSinceLastCharge: null,
    isCharging: false,
    chargingLastEndAt: null,
    ...fields,
  }
}

const NOW = Date.parse('2026-11-03T21:31:20Z')

// Counters a BEV's gateway already scaled, and a plug-in hybrid told its pack is the reported one.
const BEV = counterScale('bev', null, 72.5)
const PHEV = counterScale('phev', 72.5, 72.5)
const HEV = counterScale('hev', null, 72.5)

describe('todaysEnergyKwh', () => {
  // Issue #551: the MG ZS EV's day counter read 141.12 kWh with 11.12 kWh used since the last charge.
  it('drops a day counter that holds more than left the battery since the last charge', () => {
    const status = today({ powerUsageOfDay: 141.12, powerUsageSinceLastCharge: 11.12 })
    expect(todaysEnergyKwh(status, null, BEV, NOW)).toBeNull()
  })

  it('keeps a day counter that fits, with room for regeneration', () => {
    expect(
      todaysEnergyKwh(
        today({ powerUsageOfDay: 5.4, powerUsageSinceLastCharge: 25 }),
        null,
        BEV,
        NOW,
      ),
    ).toBe(5.4)
    expect(
      todaysEnergyKwh(
        today({ powerUsageOfDay: 7.5, powerUsageSinceLastCharge: 6 }),
        null,
        BEV,
        NOW,
      ),
    ).toBe(7.5)
  })

  // Worked out by the API around the day's charges, which a car without counters does not date.
  it('keeps a figure read off the battery, whatever was used since the last charge', () => {
    const status = today({
      powerUsageOfDay: 9,
      powerUsageOfDayCalculated: true,
      powerUsageSinceLastCharge: 1.6,
    })
    expect(todaysEnergyKwh(status, null, BEV, NOW)).toBe(9)
  })

  it("does not hold a worked-out figure since the last charge against the car's own counter", () => {
    const status = today({
      powerUsageOfDay: 12,
      powerUsageSinceLastCharge: 1.6,
      powerUsageSinceLastChargeCalculated: true,
    })
    expect(todaysEnergyKwh(status, null, BEV, NOW)).toBe(12)
  })

  it('keeps the counter when a charge today may have started the other one again', () => {
    const charged = { powerUsageOfDay: 22, powerUsageSinceLastCharge: 2 }
    expect(
      todaysEnergyKwh(
        today({ ...charged, chargingLastEndAt: '2026-11-03T12:00:00Z' }),
        null,
        BEV,
        NOW,
      ),
    ).toBe(22)
    expect(todaysEnergyKwh(today({ ...charged, isCharging: true }), null, BEV, NOW)).toBe(22)
    expect(
      todaysEnergyKwh(
        today({ ...charged, chargingLastEndAt: '2026-10-30T12:00:00Z' }),
        null,
        BEV,
        NOW,
      ),
    ).toBeNull()
  })

  it('keeps the counter without a since-last-charge reading to check it against', () => {
    expect(todaysEnergyKwh(today({ powerUsageOfDay: 60 }), null, BEV, NOW)).toBe(60)
    expect(todaysEnergyKwh(today({}), null, BEV, NOW)).toBeNull()
  })

  // Issue #551, 8 November: the ZS EV charged during an 82 km day, so the live check stood aside
  // and the dashboard showed the day counter's 118.1 kWh. The statistics page showed 17.9 kWh.
  describe('with the API row for today', () => {
    const chargedToday = today({
      powerUsageOfDay: 118.1,
      powerUsageSinceLastCharge: 8.2,
      chargingLastEndAt: '2026-11-03T13:00:00Z',
    })
    const day = (fields: Partial<TodayStat> = {}): TodayStat => ({
      date: localDateKey(new Date(NOW)),
      sinceChargeTotal: 17.9,
      counterUnbacked: true,
      ...fields,
    })

    it('shows the day off the since-last-charge counter, as the statistics do', () => {
      expect(todaysEnergyKwh(chargedToday, day(), BEV, NOW)).toBe(17.9)
    })

    it('keeps the live counter when the API found it sound', () => {
      const sound = today({ powerUsageOfDay: 5.4, powerUsageSinceLastCharge: 25 })
      expect(todaysEnergyKwh(sound, day({ counterUnbacked: false }), BEV, NOW)).toBe(5.4)
    })

    it('still checks a live reading the API row does not cover yet', () => {
      const jumped = today({ powerUsageOfDay: 141.12, powerUsageSinceLastCharge: 11.12 })
      expect(todaysEnergyKwh(jumped, day({ counterUnbacked: false }), BEV, NOW)).toBeNull()
    })

    // The check compares the two counters on the pack they came on, before rescaling.
    it('rescales the day it settles on', () => {
      const phev = counterScale('phev', 23, 72.5)
      expect(todaysEnergyKwh(chargedToday, day(), phev, NOW)).toBeCloseTo(5.68, 2)
      const sound = today({ powerUsageOfDay: 68.8, powerUsageSinceLastCharge: 68.8 })
      expect(todaysEnergyKwh(sound, null, phev, NOW)).toBeCloseTo(21.83, 2)
    })

    it("ignores yesterday's row after midnight", () => {
      expect(todaysEnergyKwh(chargedToday, day({ date: '2026-11-02' }), BEV, NOW)).toBe(118.1)
    })
  })
})

describe('dailyCounterTotal', () => {
  const unbacked = { counterTotal: 134.24, sinceChargeTotal: 0.75, counterUnbacked: true }

  it('reads a plug-in day off the since-last-charge counter when the day counter is unbacked', () => {
    expect(dailyCounterTotal(unbacked, BEV)).toBe(0.75)
    expect(dailyCounterTotal(unbacked, PHEV)).toBe(0.75)
    expect(dailyCounterTotal({ ...unbacked, counterUnbacked: false }, BEV)).toBe(134.24)
  })

  // A hybrid's two counters hold fuel and were never checked against each other on one.
  it('leaves a hybrid on its day counter', () => {
    expect(dailyCounterTotal(unbacked, HEV)).toBe(134.24)
  })
})

describe('counterOverDistance', () => {
  const day = (
    counterTotal: number | null,
    distanceKm: number | null,
    counterUnbacked = false,
  ) => ({
    counterTotal,
    sinceChargeTotal: 0.75,
    counterUnbacked,
    distanceKm,
  })

  it('adds up only the days that counted both, a parked day included', () => {
    const used = counterOverDistance(
      [day(3, 20), day(0.4, 0), day(null, 12), day(2, null), day(5, 30)],
      BEV,
    )
    expect(used?.counter).toBeCloseTo(8.4, 6)
    expect(used?.distanceKm).toBe(50)
  })

  // The ZS EV's 4 km day from issue #551: its day counter read 134.24 kWh.
  it('takes the since-last-charge figure for a day whose day counter ran away', () => {
    expect(counterOverDistance([day(134.24, 4, true)], BEV)).toEqual({
      counter: 0.75,
      distanceKm: 4,
    })
  })

  it('is null without a day that counted both', () => {
    expect(counterOverDistance([day(3, null), day(null, 20)], BEV)).toBeNull()
  })

  it('combines two stretches, or keeps the one there is', () => {
    const a = { counter: 1, distanceKm: 10 }
    expect(addCounterOverDistance(a, { counter: 2, distanceKm: 5 })).toEqual({
      counter: 3,
      distanceKm: 15,
    })
    expect(addCounterOverDistance(null, a)).toBe(a)
    expect(addCounterOverDistance(a, null)).toBe(a)
    expect(addCounterOverDistance(null, null)).toBeNull()
  })
})

describe('efficiency', () => {
  it('is Wh/km off a plug-in counter', () => {
    expect(efficiency({ counter: 9, distanceKm: 60 }, 'kwh')).toEqual({
      quantity: 'energyPerDistance',
      metric: 150,
    })
  })

  it('is L/100 km off a hybrid counter', () => {
    expect(efficiency({ counter: 394, distanceKm: 59 }, 'litres')?.quantity).toBe('fuelConsumption')
    expect(efficiency({ counter: 394, distanceKm: 59 }, 'litres')?.metric).toBeCloseTo(6.68, 2)
  })

  // Some cars count whole kilometres, so a few kilometres say little about efficiency.
  it('waits for enough driving to mean something', () => {
    expect(efficiency({ counter: 0.75, distanceKm: 4 }, 'kwh')).toBeNull()
    expect(efficiency(null, 'kwh')).toBeNull()
  })
})

describe('whPerKm', () => {
  it('converts kWh over km to Wh/km', () => {
    // Issue #284: 16 kWh over 85 km on an MG IM5
    expect(whPerKm(16, 85)).toBeCloseTo(188.24, 2)
  })

  it('returns null without energy or distance', () => {
    expect(whPerKm(null, 10)).toBeNull()
    expect(whPerKm(5, null)).toBeNull()
  })

  it('returns null when no distance has been driven', () => {
    expect(whPerKm(0.4, 0)).toBeNull()
  })
})

describe('litres', () => {
  it('reads the hybrid fuel counter as litres', () => {
    // An MG HS Hybrid+ reporting 394 has burned 3.94 L, not 394 kWh
    expect(litres(394)).toBeCloseTo(3.94, 2)
    expect(litres(0)).toBe(0)
  })

  it('returns null without a reading', () => {
    expect(litres(null)).toBeNull()
  })
})

describe('litresPer100Km', () => {
  it('turns the fuel counter and distance into L/100 km', () => {
    // 3.94 L over 59 km on an MG HS Hybrid+
    expect(litresPer100Km(394, 59)).toBeCloseTo(6.68, 2)
    // A short cold run burns more per km: 1.715 L over 14 km
    expect(litresPer100Km(171.5, 14)).toBeCloseTo(12.25, 2)
  })

  it('returns null without a reading or distance', () => {
    expect(litresPer100Km(null, 59)).toBeNull()
    expect(litresPer100Km(394, null)).toBeNull()
    expect(litresPer100Km(394, 0)).toBeNull()
  })
})

describe('hvBatteryReading', () => {
  it('rescales a hybrid to its configured capacity instead of the gateway figure', () => {
    // The gateway scales 78.3% by an EV-sized 72.5 kWh; the pack actually holds 1.83 kWh
    const reading = hvBatteryReading(
      hv({ evSocPercent: 78.3, hvSocKwh: 56.8, hvTotalCapacityKwh: 72.5 }),
      'hev',
      1.83,
    )

    expect(reading.socPercent).toBe(78.3)
    expect(reading.capacityKwh).toBe(1.83)
    expect(reading.storedKwh).toBeCloseTo(1.43, 2)
  })

  it('shows a hybrid no kWh at all until the real capacity is configured', () => {
    const reading = hvBatteryReading(
      hv({ evSocPercent: 78.3, hvSocKwh: 56.8, hvTotalCapacityKwh: 72.5 }),
      'hev',
      null,
    )

    expect(reading.socPercent).toBe(78.3)
    expect(reading.capacityKwh).toBeNull()
    expect(reading.storedKwh).toBeNull()
  })

  it('keeps what the gateway reports for a car that really has a traction battery', () => {
    const reading = hvBatteryReading(
      hv({ evSocPercent: 80, hvSocKwh: 58, hvTotalCapacityKwh: 72.5 }),
      'bev',
      null,
    )

    expect(reading.capacityKwh).toBe(72.5)
    expect(reading.storedKwh).toBeCloseTo(58, 2)
  })

  it.each(['phev', 'unknown'] as const)(
    'shows a %s no kWh until the real capacity is configured',
    (vehicleType) => {
      // Issue #571: a plug-in hybrid at 95% reported 68.9 of 72.5 kWh; its pack is about 23 kWh
      const reading = hvBatteryReading(
        hv({ evSocPercent: 95, hvSocKwh: 68.88, hvTotalCapacityKwh: 72.5 }),
        vehicleType,
        null,
      )

      expect(reading.socPercent).toBe(95)
      expect(reading.capacityKwh).toBeNull()
      expect(reading.storedKwh).toBeNull()
    },
  )

  it('rescales a plug-in hybrid to its configured capacity', () => {
    const reading = hvBatteryReading(
      hv({ evSocPercent: 95, hvSocKwh: 68.88, hvTotalCapacityKwh: 72.5 }),
      'phev',
      23,
    )

    expect(reading.capacityKwh).toBe(23)
    expect(reading.storedKwh).toBeCloseTo(21.85, 2)
  })

  it('still derives the percentage from the reported pair on a plug-in hybrid', () => {
    const reading = hvBatteryReading(
      hv({ hvSocKwh: 36.25, hvTotalCapacityKwh: 72.5 }),
      'phev',
      null,
    )

    expect(reading.socPercent).toBeCloseTo(50, 5)
    expect(reading.storedKwh).toBeNull()
  })

  it('falls back to the reported ratio when no percentage is published', () => {
    const reading = hvBatteryReading(hv({ hvSocKwh: 36.25, hvTotalCapacityKwh: 72.5 }), 'bev', null)

    expect(reading.socPercent).toBeCloseTo(50, 5)
    expect(reading.storedKwh).toBeCloseTo(36.25, 5)
  })

  it('reports nothing when the vehicle publishes no charge at all', () => {
    const reading = hvBatteryReading(hv({}), 'phev', null)

    expect(reading.socPercent).toBeNull()
    expect(reading.storedKwh).toBeNull()
    expect(reading.capacityKwh).toBeNull()
  })
})

describe('chargingPowerKw', () => {
  it("is the onboard charger's figure on AC", () => {
    expect(chargingPowerKw(4.3427, 2.5071, -4.0)).toBe(4.3427)
  })

  it("is the battery's own power on DC, where the onboard charger reads zero", () => {
    expect(chargingPowerKw(0, null, -75)).toBe(75)
    expect(chargingPowerKw(null, null, -75)).toBe(75)
  })

  it('is what the onboard charger says when the battery says nothing either', () => {
    expect(chargingPowerKw(0, null, 0)).toBe(0)
    expect(chargingPowerKw(null, null, null)).toBeNull()
  })
})

describe('chargerPowerKw', () => {
  it('picks the single-phase figure when the battery takes about that much', () => {
    // Issue #570: a plug-in hybrid on a single-phase charger, the battery taking 4.0 kW
    expect(chargerPowerKw(4.3427, 2.5071, -4.0)).toBe(4.3427)
  })

  it('picks the three-phase figure on a three-phase charger', () => {
    expect(chargerPowerKw(19.05, 11.0, -10.4)).toBe(11.0)
  })

  it('falls back to the three-phase figure without a battery power to compare with', () => {
    expect(chargerPowerKw(4.3, 2.5, null)).toBe(2.5)
    expect(chargerPowerKw(4.3, 2.5, 0)).toBe(2.5)
  })

  it('shows whichever figure there is', () => {
    expect(chargerPowerKw(3.68, null, -3.4)).toBe(3.68)
    expect(chargerPowerKw(null, 11, -10.4)).toBe(11)
    expect(chargerPowerKw(null, null, -3)).toBeNull()
  })
})

describe('chargeEndPercent', () => {
  it('reads the kWh the last charge ended at against the capacity they share', () => {
    // Issue #573: a full plug-in hybrid, both figures on MG's nominal 72.5 kWh pack
    expect(chargeEndPercent({ lastChargeEndingPower: 72.4, hvTotalCapacityKwh: 72.5 })).toBeCloseTo(
      99.86,
      2,
    )
    expect(chargeEndPercent({ lastChargeEndingPower: 40.8, hvTotalCapacityKwh: 51 })).toBeCloseTo(
      80,
    )
  })

  it('stays within 0 to 100 when the two figures drift apart', () => {
    expect(chargeEndPercent({ lastChargeEndingPower: 73, hvTotalCapacityKwh: 72.5 })).toBe(100)
  })

  it('has no percentage without both figures', () => {
    expect(chargeEndPercent({ lastChargeEndingPower: null, hvTotalCapacityKwh: 72.5 })).toBeNull()
    expect(chargeEndPercent({ lastChargeEndingPower: 72.4, hvTotalCapacityKwh: null })).toBeNull()
    expect(chargeEndPercent({ lastChargeEndingPower: 72.4, hvTotalCapacityKwh: 0 })).toBeNull()
  })
})
