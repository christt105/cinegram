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

    <ul v-if="paired.length || loneSources.length || loneGroups.length" class="file-list" :aria-label="`${code} versions`">
      <VersionCollectionRow
        v-for="p in paired"
        :key="p.group.collection.id"
        :collection="p.group.collection"
        :version-label="p.group.label"
        :context="code"
        :duplicate="p.group.duplicate"
        :differs="differsOf.get(p.group.collection.id)"
        :jellyfin="p.jellyfin"
        movable
        @move="emit('move', p.group.collection)"
        @probe="emit('probe', p.group.collection)"
        @reidentify="emit('reidentify', p.group.collection)"
        @edit="emit('edit', p.group.collection)"
        @changed="emit('changed')"
      />
      <li v-for="ms in loneSources" :key="ms.Id" class="jf-source">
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
      <VersionCollectionRow
        v-for="g in loneGroups"
        :key="g.collection.id"
        :collection="g.collection"
        :version-label="g.label"
        :context="code"
        :duplicate="g.duplicate"
        :differs="differsOf.get(g.collection.id)"
        movable
        @move="emit('move', g.collection)"
        @probe="emit('probe', g.collection)"
        @reidentify="emit('reidentify', g.collection)"
        @edit="emit('edit', g.collection)"
        @changed="emit('changed')"
      />
    </ul>
    <p v-if="!jellyfinEpisode && inJellyfin" class="ep-missing"><MonitorX :size="14" aria-hidden="true" /> Not in Jellyfin</p>
    <p v-if="!groups.length" class="ep-missing"><CircleSlash :size="14" aria-hidden="true" /> Not on Telegram</p>
  </li>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { CircleSlash, DownloadCloud, MonitorPlay, MonitorX, UploadCloud } from 'lucide-vue-next'
import type { CatalogEpisode, TelegramCollection } from '../../api/cinegram'
import type { SeriesVersion } from '../../api/versions'
import { PAIRED_MATCHES, type UploadedFileCheck } from '../../api/titles'
import { versionFromCollection, versionFromJellyfin, formatDuration } from '../../utils/versions'
import { differingFields } from '../../utils/versionDiff'
import { formatSize } from '../../utils/format'
import CopyMark from './CopyMark.vue'
import VersionCollectionRow from './VersionCollectionRow.vue'

/**
 * One episode of a season: a Jellyfin file paired with its Telegram collection is one row, the Jellyfin files without a
 * pair keep their copy mark and Upload, the collections without one stay under their versions. Download takes the
 * chosen version.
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

const differsOf = computed(() => {
  const fields = differingFields(groups.value.map(g => versionFromCollection(g.collection)))
  return new Map(groups.value.map((g, i) => [g.collection.id, fields[i]]))
})

const paired = computed(() => {
  const byId = new Map(groups.value.map(g => [g.collection.id, g]))
  const list: { group: (typeof groups.value)[number]; source: any; jellyfin: { fileName: string; summary: string; check: UploadedFileCheck | undefined } }[] = []
  for (const ms of sources.value) {
    const check = props.checkOf(ms)
    const group = check?.collection_id != null && check.match && PAIRED_MATCHES.includes(check.match) ? byId.get(check.collection_id) : undefined
    if (!group) continue
    byId.delete(group.collection.id)
    const fileName = String(ms.Path ?? '').split(/[\\/]/).pop() || versionName(ms)
    list.push({ group, source: ms, jellyfin: { fileName, summary: summaryOf(ms), check } })
  }
  return list
})

const loneSources = computed(() => {
  const taken = new Set(paired.value.map(p => p.source))
  return sources.value.filter(ms => !taken.has(ms))
})

const loneGroups = computed(() => {
  const taken = new Set(paired.value.map(p => p.group.collection.id))
  return groups.value.filter(g => !taken.has(g.collection.id))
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
.file-list {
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
