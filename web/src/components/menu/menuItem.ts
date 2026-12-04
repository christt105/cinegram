import type { Component } from 'vue'

/** One entry of an ActionMenu. */
export interface MenuItem {
  label: string
  icon?: Component
  disabled?: boolean
  /** Red text, for destructive entries. */
  danger?: boolean
  onSelect: () => void
}
