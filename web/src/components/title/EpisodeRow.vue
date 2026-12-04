<template>
  <li class="ep-row glass-panel">
    <div class="ep-head">
      <strong class="ep-code">E{{ pad(number) }}</strong>
      <input
        v-if="editableTitle && catalogEpisode"
        :value="catalogEpisode.title"
        :aria-label="`Title of ${code}`"
        type="text"
        class="ep-title-input"
        placeholder="Episode title"
        @change="emit('rename', ($event.target as HTMLInputElement).value)"
      />
      <span v-else class="ep-title">{{ title }}</span>
      <div class="ep-actions">
        <button
          v-if="download"
          type="button"
          class="glass-button primary btn-sm"
          :title="download.fallback ? `Not in ${selectedLabel}; downloads ${download.label}` : undefined"
          :aria-label="`Download ${code} (${download.label})`"
          @click="emit('download', download.collections)"
        >
          <DownloadCloud :size="14" aria-hidden="true" /> Download<span v-if="download.fallback" class="fallback-note" aria-hidden="true">{{ download.label }}</span>
        </button>
      </div>
    </div>

    <ul v-if="jellyfinEpisode" class="jf-sources" :aria-label="`${code} in Jellyfin`">
      <li v-for="ms in sources" :key="ms.Id" class="jf-source">
        <MonitorPlay :size="14" class="jf-icon" aria-hidden="true" />
        <span v-if="sources.length > 1" class="jf-name">{{ versionName(ms) }}</span>
        <span class="jf-detail">{{ summaryOf(ms) || 'In Jellyfin' }}</span>
        <CopyMark :check="checkOf(ms)" />
        <button
          type="button"
          class="glass-button btn-sm upload-btn"
          :title="sources.length > 1 ? `Upload version ${versionName(ms)} to Telegram` : 'Upload to Telegram'"
          :aria-label="sources.length > 1 ? `Upload ${code} (${versionName(ms)}) to Telegram` : `Upload ${code} to Telegram`"
          @click="sources.length > 1 ? emit('upload', jellyfinEpisode, 'series', ms.Path) : emit('upload', jellyfinEpisode, 'series')"
        >
          <UploadCloud :size="14" aria-hidden="true" /> Upload
        </button>
      </li>
    </ul>
    <p v-else-if="inJellyfin" class="ep-missing"><MonitorX :size="14" aria-hidden="true" /> Not in Jellyfin</p>

    <ul v-if="groups.length" class="tg-list" :aria-label="`${code} on Telegram`">
      <VersionCollectionRow
        v-for="g in groups"
        :key="g.collection.id"
        :collection="g.collection"
        :version-label="g.label"
        :context="code"
        :duplicate="g.duplicate"
        movable
        @move="emit('move', g.collection)"
        @probe="emit('probe', g.collection)"
        @reidentify="emit('reidentify', g.collection)"
        @edit="emit('edit', g.collection)"
        @changed="emit('changed')"
      />
    </ul>
    <p v-else class="ep-missing"><CircleSlash :size="14" aria-hidden="true" /> Not on Telegram</p>
  </li>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { CircleSlash, DownloadCloud, MonitorPlay, MonitorX, UploadCloud } from 'lucide-vue-next'
import type { CatalogEpisode, TelegramCollection } from '../../api/cinegram'
import type { SeriesVersion } from '../../api/versions'
import type { UploadedFileCheck } from '../../api/titles'
import { versionFromJellyfin, formatDuration } from '../../utils/versions'
import { formatSize } from '../../utils/format'
import CopyMark from './CopyMark.vue'
import VersionCollectionRow from './VersionCollectionRow.vue'

/**
 * One episode of a season: its Jellyfin files with their copy marks, its Telegram collections under
 * their versions, Download in the chosen version and Upload from Jellyfin.
 */
const props = defineProps<{
  seasonNumber: number
  number: number
  jellyfinEpisode: any | null
  catalogEpisode: CatalogEpisode | null
  /** Whether the series is in Jellyfin, so a missing episode is worth saying. */
  inJellyfin: boolean
  versions: SeriesVersion[]
  selectedKey: string | null
  editableTitle: boolean
  checkOf: (source: any) => UploadedFileCheck | undefined
}>()

const emit = defineEmits<{
  rename: [title: string]
  download: [collections: TelegramCollection[]]
  upload: [target: any, mediaType: string, forcePath?: string]
  move: [collection: TelegramCollection]
  probe: [collection: TelegramCollection]
  reidentify: [collection: TelegramCollection]
  edit: [collection: TelegramCollection]
  changed: []
}>()

const pad = (n: number) => String(n).padStart(2, '0')
const code = computed(() => `S${pad(props.seasonNumber)}E${pad(props.number)}`)

const title = computed(() => {
  const jf = props.jellyfinEpisode?.Name
  if (jf) return jf
  const own = props.catalogEpisode?.title?.replace(/^Episode\s+\d+$/, '')
  return own || `Episode ${props.number}`
})

const sources = computed((): any[] => {
  const ep = props.jellyfinEpisode
  if (!ep) return []
  return ep.MediaSources?.length ? ep.MediaSources : [{ Id: ep.Id, Path: ep.Path }]
})
const versionName = (ms: any) => versionFromJellyfin(ms).name
const summaryOf = (ms: any) => {
  const v = versionFromJellyfin(ms)
  return [v.resolution, v.hdr, v.videoCodec, v.size ? formatSize(v.size) : null, formatDuration(v.durationSeconds)]
    .filter(Boolean)
    .join(' · ')
}

const collectionsById = computed(() => new Map((props.catalogEpisode?.collections ?? []).map(c => [c.id, c])))

const groups = computed(() => {
  const list: { collection: TelegramCollection; label: string; duplicate: boolean }[] = []
  const seen = new Set<number>()
  for (const v of props.versions) {
    for (const vc of v.collections) {
      if (vc.episode_number !== props.number) continue
      const collection = collectionsById.value.get(vc.id)
      if (!collection) continue
      seen.add(vc.id)
      list.push({ collection, label: v.label, duplicate: vc.duplicate })
    }
  }
  for (const collection of props.catalogEpisode?.collections ?? []) {
    if (!seen.has(collection.id)) list.push({ collection, label: collection.quality || 'No version', duplicate: false })
  }
  return list
})

const selectedLabel = computed(() => props.versions.find(v => v.key === props.selectedKey)?.label ?? 'this version')

const takeFrom = (v: SeriesVersion) =>
  v.collections
    .filter(c => c.episode_number === props.number && !c.duplicate)
    .map(c => collectionsById.value.get(c.id))
    .filter((c): c is TelegramCollection => !!c)

const download = computed(() => {
  const chosen = props.versions.find(v => v.key === props.selectedKey)
  if (chosen) {
    const collections = takeFrom(chosen)
    if (collections.length) return { collections, label: chosen.label, fallback: false }
  }
  for (const v of props.versions) {
    if (v.kind !== 'episodes' || v === chosen) continue
    const collections = takeFrom(v)
    if (collections.length) return { collections, label: v.label, fallback: true }
  }
  return null
})
</script>

<style scoped src="../item-detail/buttons.css"></style>
<style scoped>
.ep-row {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  padding: 0.75rem 0.9rem;
  border-radius: var(--r-lg);
  min-width: 0;
}
.ep-head {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  flex-wrap: wrap;
}
.ep-code {
  color: var(--jellyfin-blue);
  font-variant-numeric: tabular-nums;
}
.ep-title {
  flex: 1 1 12rem;
  font-weight: 500;
  min-width: 0;
}
.ep-title-input {
  flex: 1 1 12rem;
  min-width: 0;
  padding: 4px 8px;
  border-radius: 6px;
  background: rgba(255, 255, 255, 0.05);
  border: 1px solid rgba(255, 255, 255, 0.12);
  color: #fff;
  font-weight: 500;
}
.ep-actions {
  display: flex;
  gap: 0.4rem;
  align-items: center;
  flex-wrap: wrap;
  margin-left: auto;
}
.ep-actions .btn-sm {
  margin-left: 0;
}
.fallback-note {
  font-size: 0.7rem;
  font-weight: 500;
  opacity: 0.85;
}
.fallback-note::before {
  content: '· ';
}
.jf-sources,
.tg-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
}
.jf-source {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.5rem;
  font-size: 0.8rem;
}
.upload-btn {
  margin-left: auto;
}
.jf-icon {
  color: var(--jellyfin-blue);
  flex-shrink: 0;
}
.jf-name {
  font-weight: 600;
}
.jf-detail {
  color: var(--on-surface-variant);
}
.ep-missing {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  margin: 0;
  font-size: 0.8rem;
  color: var(--on-surface-variant);
}

@media (max-width: 768px) {
  .ep-row {
    padding: 0.7rem 0.6rem;
  }
  .ep-actions {
    width: 100%;
    margin-left: 0;
  }
  .ep-actions .glass-button,
  .upload-btn {
    min-height: 44px;
    flex: 1 1 auto;
    justify-content: center;
  }
}
</style>
