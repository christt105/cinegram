import { computed, inject, provide, ref } from 'vue'
import type { ComputedRef, InjectionKey } from 'vue'
import { fetchDownloadQueue } from '../api/cinegram'
import type { DownloadTaskRow } from '../api/cinegram'
import { usePolling } from './usePolling'

export const QUEUE_POLL_MS = 5000

export interface DownloadActivity {
  /** The queued, running or failed download of each collection that has one. */
  byCollection: ComputedRef<Map<number, DownloadTaskRow>>
  refresh: () => Promise<void>
}

const key: InjectionKey<DownloadActivity> = Symbol('download-activity')

/** Polls the download queue while the caller is mounted and the tab visible, for every component below it. */
export function provideDownloadActivity(): DownloadActivity {
  const rows = ref<DownloadTaskRow[]>([])
  const refresh = async () => {
    try {
      rows.value = await fetchDownloadQueue()
    } catch (err) {
      console.error(err)
    }
  }
  usePolling(refresh, QUEUE_POLL_MS)

  const byCollection = computed(() => {
    const map = new Map<number, DownloadTaskRow>()
    for (const row of rows.value) {
      const known = map.get(row.collection_id)
      if (!known || known.status === 'failed') map.set(row.collection_id, row)
    }
    return map
  })

  const activity: DownloadActivity = { byCollection, refresh }
  provide(key, activity)
  return activity
}

/** Null outside a page that provides it. */
export function useDownloadActivity(): DownloadActivity | null {
  return inject(key, null)
}

/** "Queued", "Downloading 45 %" or "Download failed" for a collection's task. */
export const activityLabel = (row: DownloadTaskRow) =>
  row.status === 'pending' ? 'Queued'
    : row.status === 'downloading' ? `Downloading ${row.progress} %`
    : row.status === 'failed' ? 'Download failed'
    : row.status
