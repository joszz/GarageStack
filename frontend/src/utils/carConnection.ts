/**
 * The car's connection as the menu shows it. A gateway that cannot sign in to MG gets nothing from
 * any car, so that, not the car, is the news; otherwise the car's own (settled) availability.
 */
export type CarConnectionState = 'online' | 'offline' | 'signedOut' | 'unknown'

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
