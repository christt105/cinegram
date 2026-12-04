<template>
  <div class="episode-item glass-panel" style="flex-direction: column; align-items: stretch; gap: 0;">
    <div class="ep-info" style="border-bottom: 1px solid rgba(255,255,255,0.1); padding-bottom: 0.75rem; margin-bottom: 0.75rem;">
      <strong style="color: var(--jellyfin-blue);">E{{ episode.episode_number }}</strong>
      <input v-if="editableTitle" :value="episode.title" :aria-label="`Title of ${episodeCode}`" @change="emit('rename', ($event.target as HTMLInputElement).value)" type="text" placeholder="Episode title" style="width: 60%; padding: 4px 8px; border-radius: 6px; background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.12); color: #fff; font-weight: 500;" />
      <span v-else style="font-weight: 500;">{{ episode.title?.replace(/^Episode\s+\d+$/, '') || 'Episode ' + episode.episode_number }}</span>
    </div>

    <div v-if="episode.collections && episode.collections.length > 0" class="ep-collections" style="width: 100%;">
      <div v-for="col in episode.collections" :key="col.id" class="collection-item" style="background: rgba(0,0,0,0.2); padding: 0.5rem; border-radius: 8px; margin-bottom: 0.5rem; border: 1px solid rgba(255,255,255,0.03);">
        <div style="display: flex; flex-direction: column;">
          <span style="font-size: 0.85rem; color: #d1d5db; font-weight: 500;">{{ col.name || col.quality || 'Auto' }}</span>
          <span style="font-size: 0.75rem; color: #888;">{{ col.files?.length || 0 }} files<template v-if="col.files?.length">, {{ formatSize(totalSize([col])) }}</template></span>
          <span v-if="col.local_path" style="font-size: 0.75rem; color: #4ade80; display: inline-flex; align-items: center; gap: 4px;" :title="col.local_path"><HardDriveDownload :size="12" aria-hidden="true" /> On disk</span>
          <TransferChip :collection-id="col.id" />
        </div>
        <div class="ep-actions">
          <button @click="emit('download', col)" class="glass-button primary btn-sm ep-download" :aria-label="`Download ${target(col)}`">
            <DownloadCloud :size="14" aria-hidden="true" /> Download
          </button>
          <ActionMenu :label="`More actions for ${target(col)}`" small :items="menuItems(col)" />
          <button @click="deleteCollection(col.id)" class="glass-button danger btn-sm icon-only ep-delete" title="Delete" :aria-label="`Delete ${target(col)}`">
            <Trash2 :size="14" aria-hidden="true" />
          </button>
        </div>
      </div>
    </div>
    <div v-else class="no-col" style="color: var(--text-secondary); font-size: 0.85rem;">Not backed up yet</div>
  </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { DownloadCloud, Trash2, Edit3, Search, FileSearch, HardDrive, HardDriveDownload } from 'lucide-vue-next'
import ActionMenu from '../menu/ActionMenu.vue'
import type { MenuItem } from '../menu/menuItem'
import { useCollectionActions } from '../../composables/useCollectionActions'
import type { CatalogEpisode, TelegramCollection } from '../../api/cinegram'
import { totalSize } from '../../utils/catalog'
import { formatSize } from '../../utils/format'
import TransferChip from './TransferChip.vue'

const props = defineProps<{
  episode: CatalogEpisode
  seasonNumber: number
  editableTitle: boolean
}>()

const emit = defineEmits<{
  rename: [title: string]
  download: [collection: TelegramCollection]
  probe: [collection: TelegramCollection]
  reidentify: [collection: TelegramCollection]
  edit: [collection: TelegramCollection]
  changed: []
}>()

const { deletingLocalCopy, deleteLocalCopy, deleteCollection } = useCollectionActions(() => emit('changed'))

const pad = (n: number) => n.toString().padStart(2, '0')
const episodeCode = computed(() => `S${pad(props.seasonNumber)}E${pad(props.episode.episode_number)}`)
const target = (col: TelegramCollection) => `${episodeCode.value} (${col.name || col.quality || 'Auto'})`
const menuItems = (col: TelegramCollection): MenuItem[] => [
  { label: 'Probe file on disk', icon: FileSearch, onSelect: () => emit('probe', col) },
  { label: 'Re-identify', icon: Search, onSelect: () => emit('reidentify', col) },
  { label: 'Edit', icon: Edit3, onSelect: () => emit('edit', col) },
  ...(col.local_path
    ? [{ label: deletingLocalCopy.value === col.id ? 'Deleting from disk…' : 'Delete from disk', icon: HardDrive, danger: true, disabled: deletingLocalCopy.value === col.id, onSelect: () => deleteLocalCopy(col) }]
    : [])
]
</script>

<style scoped src="./buttons.css"></style>
<style scoped src="./collection-item.css"></style>
<style scoped>
.episode-item {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 0.75rem;
  flex-wrap: wrap;
  gap: 0.5rem;
}
.ep-info {
  display: flex;
  gap: 0.5rem;
  align-items: center;
  flex: 1 1 auto;
}
.ep-collections {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
}
.ep-actions {
  display: flex;
  gap: 0.5rem;
  align-items: center;
}
.ep-actions .btn-sm {
  margin-left: 0;
}
.ep-delete {
  margin-left: auto !important;
}

@media (max-width: 768px) {
  .ep-collections {
    align-items: stretch;
  }
  .ep-actions {
    width: 100%;
  }
  .ep-actions .glass-button {
    min-height: 44px;
    justify-content: center;
  }
  .ep-delete {
    min-width: 44px;
  }
}
</style>
