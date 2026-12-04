import type { Ref } from 'vue'
import { apiUrl } from '../config'
import { useNotifications, viewInTransfers } from './useNotifications'
import { useSystemStatus } from './useSystemStatus'

/** Queues an upload to Telegram of a Jellyfin movie, series, season, episode or one of their versions. */
export function useJellyfinUpload(item: Ref<any>) {
  const notify = useNotifications()
  const { refresh: refreshStatus } = useSystemStatus()

  const uploadItem = async (target: any, mediaType: string, forcePath?: string) => {
    try {
      const payload = {
        jellyfin_id: target.Id,
        tmdb_id: item.value.ProviderIds?.Tmdb ? parseInt(item.value.ProviderIds.Tmdb) : null,
        media_type: mediaType,
        path: forcePath || target.Path || item.value.Path,
        title: target.Name || item.value.Name,
        year: item.value.ProductionYear
      }

      const res = await fetch(`${apiUrl}/uploads/enqueue`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload)
      })

      if (res.ok) {
        notify.success("Upload added to Telegram queue.", viewInTransfers)
        refreshStatus()
      } else {
        notify.error("Error queuing upload.")
      }
    } catch (e) {
      console.error(e)
      notify.error("Error queuing upload.")
    }
  }

  return { uploadItem }
}
