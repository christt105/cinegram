import { inject, provide, readonly, ref } from 'vue'
import type { DeepReadonly, InjectionKey, Ref } from 'vue'

export type ToastKind = 'success' | 'info' | 'error'

export interface ToastAction {
  label: string
  /** A route path. */
  to: string
}

export interface Toast {
  id: number
  kind: ToastKind
  message: string
  action?: ToastAction
}

export interface ToastOptions {
  action?: ToastAction
  /** Stays until dismissed, as errors always do. */
  sticky?: boolean
}

export interface Notifications {
  toasts: DeepReadonly<Ref<Toast[]>>
  success: (message: string, options?: ToastOptions) => void
  info: (message: string, options?: ToastOptions) => void
  /** Stays until dismissed. */
  error: (message: string, options?: ToastOptions) => void
  dismiss: (id: number) => void
  /** Holds the auto-dismiss timers while the pointer or focus is on a toast. */
  pause: () => void
  resume: () => void
}

export const AUTO_DISMISS_MS = 5000

/** The action most enqueue toasts carry. */
export const viewInTransfers: ToastOptions = { action: { label: 'View in Transfers', to: '/queue' } }

const key: InjectionKey<Notifications> = Symbol('notifications')

interface Timer {
  handle: ReturnType<typeof setTimeout> | null
  remaining: number
  startedAt: number
}

/** Toasts for every component below the caller; App renders them with ToastRegion. */
export function provideNotifications(): Notifications {
  const toasts = ref<Toast[]>([])
  const timers = new Map<number, Timer>()
  let nextId = 1
  let paused = false

  const dismiss = (id: number) => {
    const timer = timers.get(id)
    if (timer?.handle) clearTimeout(timer.handle)
    timers.delete(id)
    toasts.value = toasts.value.filter(t => t.id !== id)
  }

  const start = (id: number, timer: Timer) => {
    timer.startedAt = Date.now()
    timer.handle = setTimeout(() => dismiss(id), timer.remaining)
  }

  const push = (kind: ToastKind, message: string, options: ToastOptions = {}) => {
    const id = nextId++
    toasts.value = [...toasts.value, { id, kind, message, action: options.action }]
    if (kind !== 'error' && !options.sticky) {
      const timer: Timer = { handle: null, remaining: AUTO_DISMISS_MS, startedAt: 0 }
      timers.set(id, timer)
      if (!paused) start(id, timer)
    }
  }

  const pause = () => {
    paused = true
    for (const timer of timers.values()) {
      if (!timer.handle) continue
      clearTimeout(timer.handle)
      timer.handle = null
      timer.remaining = Math.max(0, timer.remaining - (Date.now() - timer.startedAt))
    }
  }

  const resume = () => {
    paused = false
    for (const [id, timer] of timers) if (!timer.handle) start(id, timer)
  }

  const api: Notifications = {
    toasts: readonly(toasts),
    success: (message, options) => push('success', message, options),
    info: (message, options) => push('info', message, options),
    error: (message, options) => push('error', message, options),
    dismiss,
    pause,
    resume,
  }
  provide(key, api)
  return api
}

export function useNotifications(): Notifications {
  const api = inject(key)
  if (!api) throw new Error('useNotifications() needs provideNotifications() in an ancestor')
  return api
}
