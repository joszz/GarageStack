/**
 * The car's connection as the menu shows it. A gateway that cannot sign in to MG gets nothing from
 * any car, so that, not the car, is the news; otherwise the car's own (settled) availability.
 */
export type CarConnectionState = 'online' | 'offline' | 'signedOut' | 'unknown'

/**
 * What the menu's row says. Without the server this page hears nothing new about the car, so its
 * last known state would pass for the current one: the missing server is the news then.
 */
export type MenuConnectionState = CarConnectionState | 'noServer'

/** The state with the words the menu and its dialog show for it. */
export interface CarConnection {
  state: CarConnectionState
  text: string
}

export function carConnectionState(
  available: boolean | null,
  gatewaySignedOut: boolean,
): CarConnectionState {
  if (gatewaySignedOut) return 'signedOut'
  if (available === null) return 'unknown'
  return available ? 'online' : 'offline'
}

export function menuConnectionState(
  car: CarConnectionState,
  serverReachable: boolean,
): MenuConnectionState {
  return serverReachable ? car : 'noServer'
}
