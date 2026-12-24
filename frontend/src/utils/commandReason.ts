/**
 * Why a command did not go through, as the key of a translated sentence, or null for a reason
 * that is not known here and is shown in the gateway's own words.
 *
 * The gateway passes on what MG answers, in English: "return code: 4, message: The remote control
 * instruction failed, please try again later." The code says which it is, whatever the wording,
 * except for 8, which MG uses for several refusals that only the text tells apart.
 */
export function commandReasonKey(detail: string): string | null {
  const code = /^return code: (\d+)\b/.exec(detail)?.[1]
  switch (code) {
    case '4':
      return 'control.reason.unreachable'
    case '6':
      return 'control.reason.unavailable'
    case '8':
      if (/in progress/i.test(detail)) return 'control.reason.busy'
      return /not locked/i.test(detail) ? 'control.reason.notLocked' : null
    case '401':
    case '403':
      return 'control.reason.signIn'
    case '500':
      return 'control.reason.noReply'
  }
  if (detail.startsWith('relogin failed')) return 'control.reason.signIn'
  return detail === 'unexpected error' ? 'control.reason.noReply' : null
}

/** The reason in the interface language where it is known, else as the gateway gave it. */
export function commandReasonText(detail: string, t: (key: string) => string): string {
  const key = commandReasonKey(detail)
  return key ? t(key) : detail
}
