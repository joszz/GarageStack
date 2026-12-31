/**
 * For every @vueform/multiselect's `aria`: takes off what the library puts on its combobox and that
 * role does not have, which a screen reader may read wrong. That more than one can be chosen is the
 * list's to say, and there the library says it too.
 */
export const MULTISELECT_ARIA = { 'aria-placeholder': null, 'aria-multiselectable': null } as const
