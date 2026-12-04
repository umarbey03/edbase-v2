import type { IconName } from './icon-names'

/** `ContextMenu.vue` bandi (2026-12-04). */
export interface ContextMenuItem {
  key: string
  label: string
  icon: IconName
  danger?: boolean
}
