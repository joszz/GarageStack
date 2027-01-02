/**
 * For requests that can overlap, such as a filter changed twice: the answer arriving last is not
 * always the one asked for last, and only that one may be shown.
 */
export function newestRequest() {
  let newest = 0
  return {
    /** Starts a request. The function returned says whether it is still the newest one. */
    start(): () => boolean {
      const request = ++newest
      return () => request === newest
    },
    /** What is on its way is no longer wanted, without a new request taking its place. */
    drop(): void {
      newest += 1
    },
  }
}
