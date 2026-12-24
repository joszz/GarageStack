import { describe, expect, it } from 'vitest'
import en from '@/locales/en.json'
import { commandReasonKey, commandReasonText } from '@/utils/commandReason'

// The gateway's answers as it publishes them, after "Failed: ".
describe('commandReasonKey', () => {
  it.each([
    [
      'return code: 4, message: The remote control instruction failed, please try again later.',
      'unreachable',
    ],
    ['return code: 6, message: Service unavailable', 'unavailable'],
    [
      'return code: 8, message: Other remote command in progress. Please try again later.(3)',
      'busy',
    ],
    ['return code: 8, message: The vehicle is not locked', 'notLocked'],
    ['return code: 401, message: Unauthorized', 'signIn'],
    ['relogin failed (return code: 6, message: Service unavailable)', 'signIn'],
    ['return code: 500, message: API call failed unexpectedly', 'noReply'],
    ['unexpected error', 'noReply'],
  ] as const)('knows %s', (detail, reason) => {
    expect(commandReasonKey(detail)).toBe(`control.reason.${reason}`)
    expect(en.control.reason[reason]).toBeTruthy()
  })

  it.each(['return code: 8, message: Something new', 'return code: 40, message: x', 'Not online'])(
    'leaves %s in the words it came in',
    (detail) => {
      expect(commandReasonText(detail, (key) => key)).toBe(detail)
    },
  )
})
