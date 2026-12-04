<template>
  <li class="col-row">
    <div class="col-info">
      <span class="col-version">{{ versionLabel }}</span>
      <span class="col-detail">
        <template v-if="collection.files?.length">{{ formatSize(totalSize([collection])) }}</template>
        <template v-else>No files</template>
        <template v-if="collection.files && collection.files.length > 1">, {{ collection.files.length }} files</template>
        <template v-if="duplicate">, duplicate</template>
      </span>
      <span v-if="collection.name" class="col-name" :title="collection.name">{{ collection.name }}</span>
      <span class="col-chips">
        <span v-if="collection.local_path" class="state-chip on-disk" :title="collection.local_path">
          <HardDriveDownload :size="12" aria-hidden="true" /> On disk
        </span>
        <TransferChip :collection-id="collection.id" />
      </span>
    </div>
    <div class="col-actions">
      <button v-if="showDownload" type="button" class="glass-button primary btn-sm" :aria-label="`Download ${target}`" @click="emit('download')">
        <DownloadCloud :size="14" aria-hidden="true" /> Download
      </button>
      <ActionMenu :label="`More actions for ${target}`" small :items="menuItems" />
    </div>
  </li>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { DownloadCloud, Edit3, FileSearch, FolderInput, HardDrive, HardDriveDownload, Search, Trash2 } from 'lucide-vue-next'
import type { TelegramCollection } from '../../api/cinegram'
import { totalSize } from '../../utils/catalog'
import { formatSize } from '../../utils/format'
import { useCollectionActions } from '../../composables/useCollectionActions'
import ActionMenu from '../menu/ActionMenu.vue'
import type { MenuItem } from '../menu/menuItem'
import TransferChip from '../item-detail/TransferChip.vue'

/** One Telegram collection of a season, under the version it belongs to, with its state and "More" actions. */
const props = defineProps<{
  collection: TelegramCollection
  /** The version's label, or a fallback for collections outside every version. */
  versionLabel: string
  /** "S02E07" or "Season 2 pack", for the actions' accessible names. */
  context: string
  duplicate?: boolean
  /** Offers "Move to version"; season packs are a version of their own and cannot move. */
  movable?: boolean
  /** A Download button of its own, for season packs. */
  showDownload?: boolean
}>()

const emit = defineEmits<{
  download: []
  move: []
  probe: []
  reidentify: []
  edit: []
  changed: []
}>()

const { deletingLocalCopy, deleteLocalCopy, deleteCollection } = useCollectionActions(() => emit('changed'))

const target = computed(() => `${props.context} (${props.versionLabel})`)

const menuItems = computed((): MenuItem[] => {
  const col = props.collection
  const items: MenuItem[] = []
  if (props.movable) items.push({ label: 'Move to version', icon: FolderInput, onSelect: () => emit('move') })
  items.push(
    { label: 'Probe file on disk', icon: FileSearch, onSelect: () => emit('probe') },
    { label: 'Re-identify', icon: Search, onSelect: () => emit('reidentify') },
    { label: 'Edit', icon: Edit3, onSelect: () => emit('edit') },
  )
  if (col.local_path) {
    items.push({
      label: deletingLocalCopy.value === col.id ? 'Deleting from disk…' : 'Delete from disk',
      icon: HardDrive,
      danger: true,
      disabled: deletingLocalCopy.value === col.id,
      onSelect: () => deleteLocalCopy(col),
    })
  }
  items.push({ label: 'Delete', icon: Trash2, danger: true, onSelect: () => deleteCollection(col.id) })
  return items
})
</script>

<style scoped src="../item-detail/buttons.css"></style>
<style scoped>
.col-row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.75rem;
  padding: 0.45rem 0.6rem;
  border-radius: var(--r-lg);
  background: rgba(0, 0, 0, 0.2);
  border: 1px solid rgba(255, 255, 255, 0.04);
}
.col-info {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  column-gap: 0.6rem;
  row-gap: 0.2rem;
  min-width: 0;
}
.col-version {
  font-size: 0.85rem;
  font-weight: 600;
}
.col-detail {
  font-size: 0.8rem;
  color: var(--on-surface-variant);
  font-variant-numeric: tabular-nums;
}
.col-name {
  flex-basis: 100%;
  font-size: 0.75rem;
  color: var(--on-surface-variant);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.col-chips {
  display: inline-flex;
  gap: 0.4rem;
  flex-wrap: wrap;
}
.state-chip {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 8px;
  border-radius: var(--r-full);
  font-size: 0.75rem;
  font-weight: 600;
}
.state-chip.on-disk {
  background: rgba(34, 197, 94, 0.14);
  color: #7ee2a8;
}
.col-actions {
  display: flex;
  gap: 0.4rem;
  align-items: center;
  flex-shrink: 0;
}

@media (max-width: 768px) {
  .col-actions .glass-button {
    min-height: 44px;
    min-width: 44px;
    justify-content: center;
  }
}
</style>
