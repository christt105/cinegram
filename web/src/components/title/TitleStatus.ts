import type { Component } from 'vue'

/** One entry of the title page's status line. */
export interface TitleStatus {
  text: string
  tone: 'good' | 'partial' | 'none' | 'active' | 'info'
  icon: Component
}
