import { onMounted, onUnmounted } from 'vue'

/** Runs `task` on mount and every `intervalMs` while the tab is visible, and again when it becomes visible. */
export function usePolling(task: () => unknown, intervalMs: number) {
  let timer: ReturnType<typeof setInterval> | null = null

  const stop = () => {
    if (timer) clearInterval(timer)
    timer = null
  }
  const start = () => {
    stop()
    timer = setInterval(() => { if (!document.hidden) task() }, intervalMs)
  }
  const onVisibility = () => {
    if (document.hidden) stop()
    else {
      task()
      start()
    }
  }

  onMounted(() => {
    task()
    start()
    document.addEventListener('visibilitychange', onVisibility)
  })
  onUnmounted(() => {
    stop()
    document.removeEventListener('visibilitychange', onVisibility)
  })
}
