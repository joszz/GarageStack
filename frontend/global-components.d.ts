import type { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'

// Components registered for the whole app (src/plugins/fontAwesome.ts), so that templates check
// their props.
declare module 'vue' {
  interface GlobalComponents {
    FontAwesomeIcon: typeof FontAwesomeIcon
  }
}
