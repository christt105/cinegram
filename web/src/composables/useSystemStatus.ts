import { computed, inject, onMounted, onUnmounted, provide, readonly, ref } from 'vue'
import type { ComputedRef, DeepReadonly, InjectionKey, Ref } from 'vue'
import { fetchHealth, fetchStatus } from '../api/cinegram'
import type { HealthReport, LoopState, StatusReport } from '../api/cinegram'

export type Tone = 'good' | 'warn' | 'bad'

export interface Verdict {
  tone: Tone
  /** A few words for the sidebar and the phone's System entry. */
  text: string
}

export interface SystemStatus {
  health: DeepReadonly<Ref<HealthReport | null>>
  healthError: Readonly<Ref<string | null>>
  status: DeepReadonly<Ref<StatusReport | null>>
  statusError: Readonly<Ref<string | null>>
  verdict: ComputedRef<Verdict | null>
  /** Whether the download and upload loops cannot run, and why, in a sentence. */
  queuesStopped: ComputedRef<string | null>
  refresh: () => Promise<void>
}

export const POLL_INTERVAL_MS = 15000

/** Display names of the server's loops. */
export const loopLabel: Record<string, string> = {
  Downloader: 'Downloads',
  Uploader: 'Uploads',
  WatchedFolder: 'Downloads folder watcher',
  WatchResume: 'Watch resume',
  Queue: 'Task queue',
  Heartbeat: 'Telegram heartbeat',
  AccountHeartbeat: 'Account heartbeat',
  JellyfinBackup: 'Jellyfin backup',
}

const QUEUE_LOOPS = ['Downloader', 'Uploader']
const BROKEN: LoopState[] = ['crashed', 'stopped']

const key: InjectionKey<SystemStatus> = Symbol('system-status')

export function systemVerdict(health: HealthReport | null, healthError: string | null,
  status: StatusReport | null, statusError: string | null): Verdict | null {
  if (healthError) return { tone: 'bad', text: 'Server unreachable' }
  if (!health) return null

  const broken = health.loops.find(loop => BROKEN.includes(loop.state))
  if (broken) {
    const name = loopLabel[broken.name] ?? broken.name
    return { tone: 'bad', text: `${name} loop ${broken.state}` }
  }
  if (health.bot.state === 'failed') return { tone: 'bad', text: 'Bot failed to start' }
  if (health.bot.state === 'ready' && health.bot.answering === false) return { tone: 'bad', text: 'Telegram not answering' }
  if (health.account?.answering === false) return { tone: 'bad', text: 'Account not answering' }
  if (health.status === 'unhealthy') return { tone: 'bad', text: 'Unhealthy' }

  const jellyfin = status?.jellyfin
  if (jellyfin?.configured && jellyfin.reachable && !jellyfin.authenticated) {
    return { tone: 'bad', text: 'Jellyfin token rejected' }
  }

  if (health.status === 'disabled') return { tone: 'warn', text: 'Bot disabled' }
  if (health.status === 'starting') return { tone: 'warn', text: 'Bot starting' }
  if (jellyfin && !jellyfin.configured) return { tone: 'warn', text: 'Jellyfin not configured' }
  if (jellyfin && !jellyfin.reachable) return { tone: 'warn', text: 'Jellyfin unreachable' }
  if (statusError) return { tone: 'warn', text: 'Status unavailable' }
  if (health.warnings.length) return { tone: 'warn', text: 'Check warnings' }
  if (!status) return null
  return { tone: 'good', text: 'All systems running' }
}

export function queuesStoppedReason(health: HealthReport | null): string | null {
  if (!health) return null
  if (health.bot.state === 'disabled') return 'Queues are stopped: the bot is disabled.'
  if (health.bot.state === 'failed') return 'Queues are stopped: the bot failed to start.'
  const broken = health.loops.filter(loop => QUEUE_LOOPS.includes(loop.name) && BROKEN.includes(loop.state))
  if (broken.length === 0) return null
  const names = broken.map(loop => `the ${(loopLabel[loop.name] ?? loop.name).toLowerCase()} loop ${loop.state}`)
  return `Queues are stopped: ${names.join(' and ')}.`
}

/**
 * Polls `/api/health` and `/api/status` every 15 seconds while the tab is visible, refreshes as
 * soon as it becomes visible again, and provides the result to every component below the caller.
 */
export function provideSystemStatus(): SystemStatus {
  const health = ref<HealthReport | null>(null)
  const healthError = ref<string | null>(null)
  const status = ref<StatusReport | null>(null)
  const statusError = ref<string | null>(null)

  let timer: ReturnType<typeof setTimeout> | null = null
  let latest = 0

  const load = async () => {
    const request = ++latest
    const [healthResult, statusResult] = await Promise.allSettled([fetchHealth(), fetchStatus()])
    if (request !== latest) return
    if (healthResult.status === 'fulfilled') {
      health.value = healthResult.value
      healthError.value = null
    } else {
      console.error(healthResult.reason)
      healthError.value = 'Could not reach the server.'
    }
    if (statusResult.status === 'fulfilled') {
      status.value = statusResult.value
      statusError.value = null
    } else {
      console.error(statusResult.reason)
      statusError.value = 'Could not read the counters.'
    }
  }

  const schedule = () => {
    if (timer) clearTimeout(timer)
    timer = document.visibilityState === 'hidden' ? null : setTimeout(refresh, POLL_INTERVAL_MS)
  }

  const refresh = async () => {
    if (timer) clearTimeout(timer)
    await load()
    schedule()
  }

  const onVisibilityChange = () => {
    if (document.visibilityState === 'hidden') {
      if (timer) clearTimeout(timer)
      timer = null
    } else {
      refresh()
    }
  }

  onMounted(() => {
    document.addEventListener('visibilitychange', onVisibilityChange)
    refresh()
  })

  onUnmounted(() => {
    document.removeEventListener('visibilitychange', onVisibilityChange)
    if (timer) clearTimeout(timer)
  })

  const api: SystemStatus = {
    health: readonly(health),
    healthError: readonly(healthError),
    status: readonly(status),
    statusError: readonly(statusError),
    verdict: computed(() => systemVerdict(health.value, healthError.value, status.value, statusError.value)),
    queuesStopped: computed(() => queuesStoppedReason(health.value)),
    refresh,
  }
  provide(key, api)
  return api
}

export function useSystemStatus(): SystemStatus {
  const api = inject(key)
  if (!api) throw new Error('useSystemStatus() needs provideSystemStatus() in an ancestor')
  return api
}
