import { ref } from 'vue'
import { apiUrl } from '../config'
import { useNotifications } from './useNotifications'
import { useConfirm } from './useConfirm'
import type { TelegramCollection } from '../api/cinegram'

/** Per-collection actions that run straight away, without a modal. `onChanged` reloads the title. */
export function useCollectionActions(onChanged: () => void) {
  const notify = useNotifications()
  const ask = useConfirm()
  const sendingPreview = ref<number | null>(null)
  const deletingLocalCopy = ref<number | null>(null)

  const sendCollectionPreview = async (collectionId: number) => {
    sendingPreview.value = collectionId
    try {
      const res = await fetch(`${apiUrl}/preview/collection/${collectionId}`, { method: 'POST' })
      if (res.ok) {
        notify.success('Preview sent to Telegram!')
      } else {
        const err = await res.text()
        notify.error('Error sending preview: ' + err)
      }
    } catch (err) {
      console.error(err)
      notify.error('Connection error.')
    } finally {
      sendingPreview.value = null
    }
  }

  const deleteLocalCopy = async (col: TelegramCollection) => {
    if (!(await ask({ title: 'Delete local copy', message: `Delete this file from disk?\n\n${col.local_path}\n\nThe Telegram collection is kept, so you can download it again later.`, confirmLabel: 'Delete', danger: true }))) return

    deletingLocalCopy.value = col.id
    try {
      const res = await fetch(`${apiUrl}/local/collection/${col.id}`, { method: 'DELETE' })
      if (res.ok) {
        onChanged()
      } else {
        notify.error('Error deleting the local copy: ' + await res.text())
      }
    } catch (err) {
      console.error(err)
      notify.error('Connection error.')
    } finally {
      deletingLocalCopy.value = null
    }
  }

  const deleteCollection = async (collectionId: number) => {
    if (!(await ask({ title: 'Delete collection', message: 'Are you sure you want to delete this collection from the database?', confirmLabel: 'Delete', danger: true }))) return
    try {
      const res = await fetch(`${apiUrl}/collections/${collectionId}`, { method: 'DELETE' })
      if (res.ok) {
        notify.success("Collection deleted.")
        onChanged()
      } else {
        notify.error("Failed to delete collection.")
      }
    } catch (err) {
      console.error(err)
    }
  }

  return { sendingPreview, deletingLocalCopy, sendCollectionPreview, deleteLocalCopy, deleteCollection }
}
