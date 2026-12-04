<template>
  <VersionCard :version="version" :force-open="selecting">
    <template #badges>
      <span class="state-chip">{{ partsLabel }}</span>
      <span v-if="copyDay" class="state-chip">Copy {{ copyDay }}</span>
      <span v-if="collection.local_path" class="state-chip on-disk" :title="collection.local_path">
        <HardDriveDownload :size="12" aria-hidden="true" /> On disk
      </span>
      <TransferChip :collection-id="collection.id" />
    </template>
    <template #actions>
      <button v-if="selecting" type="button" class="glass-button select-active" @click="emit('toggle-select')">
        Cancel selection
      </button>
      <template v-else>
        <button type="button" class="glass-button primary" :aria-label="`Download version ${version.name}`" @click="emit('download')">
          <DownloadCloud :size="16" aria-hidden="true" /> Download
        </button>
        <ActionMenu :label="`More actions for version ${version.name}`" text="More" :items="menuItems" />
      </template>
    </template>
    <template #details>
      <div v-if="collection.files && collection.files.length" class="files-block">
        <h4>{{ collection.files.length === 1 ? 'File on Telegram' : 'Files on Telegram' }}</h4>
        <ul class="file-list">
          <li
            v-for="f in collection.files"
            :key="f.id"
            :class="{ 'file-selected': selecting && selectedFileIds.includes(f.id) }"
          >
            <input
              v-if="selecting"
              type="checkbox"
              :checked="selectedFileIds.includes(f.id)"
              :aria-label="`Select ${f.filename}`"
              @change="emit('toggle-file', f.id)"
            />
            <span class="file-name">{{ f.filename }}</span>
            <span class="file-date">{{ formatDate(f.created_at) }}</span>
            <span class="file-size">{{ formatSize(f.filesize) }}</span>
          </li>
        </ul>
      </div>
      <p v-if="collection.local_path" class="local-path">On disk: {{ collection.local_path }}</p>
    </template>
  </VersionCard>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { DownloadCloud, Edit3, FileSearch, HardDrive, HardDriveDownload, ListChecks, Search, Send, Trash2 } from 'lucide-vue-next'
import type { TelegramCollection } from '../../api/cinegram'
import { versionFromCollection } from '../../utils/versions'
import { formatDate, formatDay, formatSize } from '../../utils/format'
import { useCollectionActions } from '../../composables/useCollectionActions'
import VersionCard from './VersionCard.vue'
import TransferChip from '../item-detail/TransferChip.vue'
import ActionMenu from '../menu/ActionMenu.vue'
import type { MenuItem } from '../menu/menuItem'

/** A Telegram collection of a movie as a version card, with Download first and the rest in "More". */
const props = defineProps<{
  collection: TelegramCollection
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

const version = computed(() => versionFromCollection(props.collection))

const partsLabel = computed(() => {
  const n = props.collection.files?.length ?? 0
  return `${n} ${n === 1 ? 'part' : 'parts'}`
})

const copyDay = computed(() => {
  const dates = (props.collection.files || []).map(f => f.created_at).filter(Boolean).sort()
  return dates.length ? formatDay(dates[dates.length - 1]) : null
})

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
      : []),
    { label: 'Delete version', icon: Trash2, danger: true, onSelect: () => deleteCollection(col.id) },
  ]
})
</script>

<style scoped src="../item-detail/buttons.css"></style>
<style scoped>
.state-chip {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 8px;
  border-radius: var(--r-full);
  font-size: 0.75rem;
  font-weight: 600;
  background: rgba(34, 197, 94, 0.12);
  color: #7ee2a8;
}
.state-chip.on-disk {
  background: rgba(74, 222, 128, 0.14);
  color: #4ade80;
}
.select-active {
  background: rgba(74, 222, 128, 0.14);
  border-color: rgba(74, 222, 128, 0.30);
  color: #4ade80;
}
.files-block h4 {
  margin: 0 0 0.35rem;
  font-size: 0.85rem;
  font-weight: 700;
  color: var(--on-surface-variant);
}
.file-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
}
.file-list li {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 0.75rem;
  padding: 0.35rem 0;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
  font-size: 0.8rem;
}
.file-name {
  flex: 1 1 auto;
  overflow-wrap: anywhere;
  min-width: 0;
}
.file-date,
.file-size {
  color: var(--on-surface-variant);
  white-space: nowrap;
  flex-shrink: 0;
}
.file-selected {
  background: rgba(74, 222, 128, 0.08);
}
.local-path {
  margin: 0;
  font-size: 0.8rem;
  color: #4ade80;
  overflow-wrap: anywhere;
}

@media (max-width: 768px) {
  .file-date {
    display: none;
  }
}
</style>
