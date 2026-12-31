import { onMounted, onUnmounted, watch, type Ref } from 'vue'

const FOCUSABLE =
  'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'

// The dialogs open right now, innermost last: only that one keeps Tab, so a dialog opened from
// another one is not fought over by both.
const openDialogs: Ref<HTMLElement | null>[] = []

function focusablesIn(container: HTMLElement): HTMLElement[] {
  return Array.from(container.querySelectorAll<HTMLElement>(FOCUSABLE)).filter(
    (element) => element.tabIndex >= 0 && !element.closest('[hidden], [inert]'),
  )
}

/**
 * Keyboard focus for a modal dialog: on opening, focus moves to `dialog` (which needs
 * tabindex="-1"), Tab and Shift+Tab cycle through its controls instead of the page behind it,
 * and on closing focus returns to whatever had it before, usually the button that opened it.
 * When what had focus goes away while the dialog is open (a deleted row, a list making room for a
 * form), focus stays in the dialog, on the row that took its place where there is one.
 */
export function useDialogFocus(dialog: Ref<HTMLElement | null>, isOpen: () => boolean): void {
  let opener: HTMLElement | null = null

  // Where focus last was, and which control of which row of a list that is, noted while it is still
  // in the page: once removed, an element no longer says where it was.
  let lastFocus: {
    element: HTMLElement
    list: Element | null
    row: number
    control: number
  } | null = null

  function onFocusin(event: FocusEvent) {
    const element = event.target
    if (!(element instanceof HTMLElement)) return
    const row = element.closest('li')
    lastFocus = {
      element,
      list: row?.parentElement ?? null,
      row: row ? Array.from(row.parentElement?.children ?? []).indexOf(row) : -1,
      control: row ? focusablesIn(row).indexOf(element) : -1,
    }
  }

  function keepFocus() {
    const container = dialog.value
    if (
      !container ||
      !lastFocus ||
      lastFocus.element.isConnected ||
      openDialogs[openDialogs.length - 1] !== dialog
    )
      return
    if (document.activeElement && document.activeElement !== document.body) return
    const { list, row, control } = lastFocus
    const rows = list && container.contains(list) ? list.children : null
    const next = rows?.[Math.min(row, rows.length - 1)]
    const controls = next instanceof HTMLElement ? focusablesIn(next) : []
    ;(controls[Math.min(control, controls.length - 1)] ?? container).focus()
  }

  const removals = new MutationObserver(keepFocus)

  function release() {
    const index = openDialogs.indexOf(dialog)
    if (index === -1) return
    openDialogs.splice(index, 1)
    removals.disconnect()
    lastFocus = null
    if (opener?.isConnected) opener.focus()
    opener = null
  }

  function hold() {
    opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    openDialogs.push(dialog)
    if (!dialog.value) return
    dialog.value.addEventListener('focusin', onFocusin)
    removals.observe(dialog.value, { childList: true, subtree: true })
    dialog.value.focus()
  }

  // Post flush, so the dialog is in the DOM by the time it is focused.
  watch(isOpen, (open) => (open ? hold() : release()), { flush: 'post' })

  function onKey(event: KeyboardEvent) {
    const container = dialog.value
    if (event.key !== 'Tab' || !container || openDialogs[openDialogs.length - 1] !== dialog) return
    const items = focusablesIn(container)
    const first = items[0]
    const last = items[items.length - 1]
    const active = document.activeElement
    if (!first || !last) {
      event.preventDefault()
      return
    }
    if (event.shiftKey && (active === first || active === container)) {
      event.preventDefault()
      last.focus()
    } else if (!event.shiftKey && active === last) {
      event.preventDefault()
      first.focus()
    } else if (!container.contains(active)) {
      event.preventDefault()
      first.focus()
    }
  }

  onMounted(() => {
    document.addEventListener('keydown', onKey)
    if (isOpen()) hold()
  })
  onUnmounted(() => {
    document.removeEventListener('keydown', onKey)
    release()
  })
}
