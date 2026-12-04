import { onMounted, ref, watch } from 'vue'
import { fetchSeriesCoverage, fetchUploadQueue } from '../api/cinegram'
import type { QueuedUpload, SeriesCoverage } from '../api/cinegram'
import { useSystemStatus } from './useSystemStatus'

/**
 * Episode coverage of the Jellyfin series and the active upload tasks, for the catalogue views.
 * Both reload when the upload counters of the system status change, so a finished upload updates
 * the badges without a manual refresh.
 */
export function useCatalogCoverage() {
  const { status } = useSystemStatus()

  const seriesCoverage = ref<Map<string, SeriesCoverage> | null>(null)
  const coverageError = ref<string | null>(null)
  const uploads = ref<QueuedUpload[]>([])

  const loadCoverage = async () => {
    try {
      const list = await fetchSeriesCoverage()
      seriesCoverage.value = new Map(list.map(c => [c.jellyfin_id, c]))
      coverageError.value = null
    } catch (e: any) {
      console.error(e)
      coverageError.value = e.message || 'Episode coverage unavailable'
    }
  }

  const loadUploads = async () => {
    try {
      uploads.value = await fetchUploadQueue()
    } catch (e) {
      console.error(e)
    }
  }

  const reload = () => Promise.all([loadCoverage(), loadUploads()])

  onMounted(reload)

  watch(
    () => {
      const u = status.value?.uploads
      return u ? `${u.running}/${u.queued}/${u.failed}` : ''
    },
    (now, before) => {
      if (before && now !== before) reload()
    },
  )

  return { seriesCoverage, coverageError, uploads, reload }
}
