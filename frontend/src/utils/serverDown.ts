/** What a proxy answers when the server behind it is down. */
const PROXY_STATUSES = new Set([502, 503, 504])

/**
 * Whether an answer comes from a proxy in front of a server that is down, which is no answer at
 * all. GarageStack refuses with some of the same statuses itself (503 for a part that is not set
 * up), always with a problem body, and then it is there and its reason is worth showing.
 */
export function isServerDown(res: Response): boolean {
  if (!PROXY_STATUSES.has(res.status)) return false
  return !res.headers.get('Content-Type')?.startsWith('application/problem+json')
}
