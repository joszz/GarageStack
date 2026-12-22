import { request, requestJson } from './apiCore'

/** Mirrors VehicleDriver.NameMaxLength. */
export const DRIVER_NAME_MAX_LENGTH = 40
/** Mirrors VehicleDriver.MaxPerVehicle. */
export const MAX_DRIVERS = 10
/** Mirrors VehicleDriver.MaxPhones. */
export const MAX_DRIVER_PHONES = 10
/** Mirrors PhonePosition.TrackerPrefix: the app's own phones, as opposed to Dawarich trackers. */
export const APP_TRACKER_PREFIX = 'app:'

/** Someone who drives the car, known by the phones they carry. */
export interface VehicleDriver {
  id: number
  name: string
  /** A Dawarich tracker's id, or `app:` and the id the installed app made for itself. */
  trackerIds: string[]
}

/** A phone a driver can be known by; `lastSeenAt` is when the app last sent a position from it. */
export interface DriverPhone {
  trackerId: string
  lastSeenAt: string | null
}

export interface VehicleDrivers {
  drivers: VehicleDriver[]
  /** The most recently seen first. */
  phones: DriverPhone[]
}

export interface VehicleDriverInput {
  name: string
  trackerIds: string[]
}

/** The driver as saved (null once removed), and how many trips the change labelled again. */
export interface VehicleDriverChange {
  driver: VehicleDriver | null
  relabelled: number
}

const base = (vin: string) => `/api/vehicles/${encodeURIComponent(vin)}/drivers`

export const driversApi = {
  list: (vin: string) => request<VehicleDrivers>(base(vin)),
  create: (vin: string, input: VehicleDriverInput) =>
    requestJson<VehicleDriverChange>(base(vin), 'POST', input),
  update: (vin: string, id: number, input: VehicleDriverInput) =>
    requestJson<VehicleDriverChange>(`${base(vin)}/${id}`, 'PUT', input),
  remove: (vin: string, id: number) =>
    requestJson<VehicleDriverChange>(`${base(vin)}/${id}`, 'DELETE'),
}
