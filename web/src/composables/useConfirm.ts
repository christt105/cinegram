import { inject, provide, readonly, ref } from 'vue'
import type { DeepReadonly, InjectionKey, Ref } from 'vue'

export interface ConfirmOptions {
  title: string
  message: string
  confirmLabel?: string
  cancelLabel?: string
  /** Red confirm button and focus on Cancel. */
  danger?: boolean
}

export interface PendingConfirm extends ConfirmOptions {
  id: number
}

export interface ConfirmApi {
  pending: DeepReadonly<Ref<PendingConfirm | null>>
  /** Resolves true when confirmed, false when cancelled or closed. */
  confirm: (options: ConfirmOptions) => Promise<boolean>
  settle: (confirmed: boolean) => void
}

const key: InjectionKey<ConfirmApi> = Symbol('confirm')

/** A promise-based confirmation dialog for every component below the caller; App renders it with ConfirmDialog. */
export function provideConfirm(): ConfirmApi {
  const pending = ref<PendingConfirm | null>(null)
  let resolver: ((confirmed: boolean) => void) | null = null
  let nextId = 1

  const settle = (confirmed: boolean) => {
    const resolve = resolver
    resolver = null
    pending.value = null
    resolve?.(confirmed)
  }

  const confirm = (options: ConfirmOptions) => {
    if (resolver) settle(false)
    pending.value = { ...options, id: nextId++ }
    return new Promise<boolean>(resolve => { resolver = resolve })
  }

  const api: ConfirmApi = { pending: readonly(pending), confirm, settle }
  provide(key, api)
  return api
}

export function useConfirm(): ConfirmApi['confirm'] {
  const api = inject(key)
  if (!api) throw new Error('useConfirm() needs provideConfirm() in an ancestor')
  return api.confirm
}
