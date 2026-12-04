<template>
  <div class="collection-item glass-panel">
    <div class="col-info">
      <div class="col-title-row">
        <strong class="col-name">{{ displayName }}</strong>
        <span v-if="collection.files && collection.files.length" class="files-chip label-caps">
          {{ collection.files.length }} {{ collection.files.length === 1 ? 'file' : 'files' }}
        </span>
        <span v-if="collection.files && collection.files.length" class="files-chip label-caps">
          <span class="sr-only">Total size </span>{{ formatSize(collectionSize) }}
        </span>
        <TransferChip :collection-id="collection.id" />
      </div>
      <span v-if="!seasonPack && collection.quality && collection.name" class="col-meta">Quality: {{ collection.quality }}</span>
      <span v-if="collection.audio_languages" class="col-meta">Audio: {{ collection.audio_languages }}</span>
      <span v-if="techSummary" class="col-meta">{{ techSummary }}</span>
      <span v-if="collection.local_path" class="col-meta" style="color: #4ade80; display: inline-flex; align-items: center; gap: 4px;" :title="collection.local_path">
        <HardDriveDownload :size="12" aria-hidden="true" /> On disk: {{ shortPath(collection.local_path) }}
      </span>

    </div>
    <div class="col-actions">
      <button v-if="selecting" @click="emit('toggle-select')" class="glass-button select-active" :class="{ 'btn-sm': seasonPack }">
        Cancel selection
      </button>
      <template v-else>
        <button @click="emit('download')" class="glass-button primary col-download" :class="{ 'btn-sm': seasonPack }" :aria-label="seasonPack ? `Download Pack: ${displayName}` : `Download version ${displayName}`">
          <DownloadCloud :size="iconSize" aria-hidden="true" /> {{ seasonPack ? 'Download Pack' : 'Download' }}
        </button>
        <ActionMenu :label="`More actions for ${seasonPack ? 'season pack' : 'version'} ${displayName}`" text="More" :small="seasonPack" :items="menuItems" />
        <button @click="deleteCollection(collection.id)" class="glass-button danger col-delete" :class="{ 'btn-sm': seasonPack }" :aria-label="`Delete ${seasonPack ? 'season pack' : 'version'} ${displayName}`">
          <Trash2 :size="iconSize" aria-hidden="true" /><span class="col-delete-text">Delete</span>
        </button>
      </template>
    </div>
    <ul v-if="collection.files && collection.files.length" class="file-list">
      <li v-for="f in collection.files" :key="f.id"
          :class="{ 'file-selected': selecting && selectedFileIds.includes(f.id) }"
          :style="selecting ? { cursor: 'pointer' } : {}"
          @click="selecting ? emit('toggle-file', f.id) : null">
        <input v-if="selecting" type="checkbox" :checked="selectedFileIds.includes(f.id)" :aria-label="`Select ${f.filename}`" @click.stop @change="emit('toggle-file', f.id)" style="flex-shrink:0;" />
        <span class="file-name">{{ f.filename }}</span>
        <span class="file-date">{{ formatDate(f.created_at) }}</span>
        <span class="file-size">{{ formatSize(f.filesize) }}</span>
      </li>
    </ul>
    <span v-else-if="!seasonPack" class="col-meta muted">No file details available.</span>
  </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { DownloadCloud, Trash2, Edit3, Search, FileSearch, HardDrive, HardDriveDownload, ListChecks, Send } from 'lucide-vue-next'
import { formatDate, formatSize, shortPath, technicalSummary } from '../../utils/format'
import { useCollectionActions } from '../../composables/useCollectionActions'
import type { TelegramCollection } from '../../api/cinegram'
import { totalSize } from '../../utils/catalog'
import TransferChip from './TransferChip.vue'
import ActionMenu from '../menu/ActionMenu.vue'
import type { MenuItem } from '../menu/menuItem'

const props = defineProps<{
  collection: TelegramCollection
  seasonPack?: boolean
  selecting: boolean
  selectedFileIds: number[]
}>()

const emit = defineEmits<{
  'toggle-select': []
  'toggle-file': [fileId: number]
  download: []
  probe: []
  reidentify: []
  edit: []
  changed: []
}>()

const { sendingPreview, deletingLocalCopy, sendCollectionPreview, deleteLocalCopy, deleteCollection } =
  useCollectionActions(() => emit('changed'))

const iconSize = computed(() => props.seasonPack ? 14 : 16)
const displayName = computed(() => props.collection.name || props.collection.quality || (props.seasonPack ? 'Full Season' : 'Full Backup'))
const menuItems = computed((): MenuItem[] => {
  const col = props.collection
  return [
    { label: 'Select files', icon: ListChecks, onSelect: () => emit('toggle-select') },
    { label: sendingPreview.value === col.id ? 'Sending…' : 'Send to Telegram', icon: Send, disabled: sendingPreview.value === col.id, onSelect: () => sendCollectionPreview(col.id) },
    { label: 'Probe file on disk', icon: FileSearch, onSelect: () => emit('probe') },
    { label: 'Re-identify', icon: Search, onSelect: () => emit('reidentify') },
    { label: 'Edit', icon: Edit3, onSelect: () => emit('edit') },
    ...(col.local_path
      ? [{ label: deletingLocalCopy.value === col.id ? 'Deleting from disk…' : 'Delete from disk', icon: HardDrive, danger: true, disabled: deletingLocalCopy.value === col.id, onSelect: () => deleteLocalCopy(col) }]
      : [])
  ]
})
const techSummary = computed(() => technicalSummary(props.collection.technical_metadata))
const collectionSize = computed(() => totalSize([props.collection]))
</script>

<style scoped src="./buttons.css"></style>
<style scoped src="./collection-item.css"></style>
<style scoped>
.col-info {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  min-width: 0;
}
.col-title-row {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
}
.col-name {
  font-size: 1.1rem;
  font-weight: 700;
  color: var(--on-surface);
}
.files-chip {
  padding: 3px 8px;
  border-radius: var(--r-full);
  background: rgba(34, 197, 94, 0.14);
  color: #7ee2a8;
  font-size: 12px;
}
.col-meta {
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}
.col-meta.muted {
  opacity: 0.6;
  font-style: italic;
}
.file-list {
  list-style: none;
  margin: 0.25rem 0 0 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  border-top: 1px solid var(--glass-border);
}
.file-list li {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 0.75rem;
  padding: 0.4rem 0;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
  font-size: 0.8rem;
}
.file-name {
  color: var(--on-surface);
  overflow-wrap: anywhere;
  min-width: 0;
}
.file-date {
  color: var(--on-surface-variant);
  font-size: 0.75rem;
  white-space: nowrap;
  flex-shrink: 0;
  opacity: 0.6;
}
.file-size {
  color: var(--on-surface-variant);
  font-family: 'Geist', 'Inter', monospace;
  white-space: nowrap;
  flex-shrink: 0;
}
.file-selected {
  background: rgba(74, 222, 128, 0.08);
}
.file-list li:has(input[type="checkbox"]) {
  gap: 0.5rem;
}
.col-actions {
  display: flex;
  gap: 0.5rem;
  flex-wrap: wrap;
  align-items: center;
}
.col-actions .btn-sm {
  margin-left: 0;
}
.col-delete {
  margin-left: auto !important;
}
.select-active {
  background: rgba(74, 222, 128, 0.14);
  border-color: rgba(74, 222, 128, 0.30);
  color: #4ade80;
}

@media (max-width: 768px) {
  .col-actions {
    width: 100%;
  }
  .col-actions .glass-button {
    min-height: 44px;
    justify-content: center;
  }
  .col-delete {
    min-width: 44px;
    padding: 0 12px;
  }
  .col-delete-text {
    display: none;
  }
}
</style>
