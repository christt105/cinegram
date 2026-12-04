<template>
  <div class="series-seasons">
    <div class="seasons-bar">
      <p class="seasons-count">{{ countLabel }}</p>
      <button v-if="jellyfin" type="button" class="glass-button" @click="emit('upload', jellyfin, 'series')">
        <UploadCloud :size="16" aria-hidden="true" /> Upload Full Series
      </button>
    </div>

    <SeasonPanel
      v-for="season in seasons"
      :key="season.number"
      :series-id="seriesId ?? 0"
      :season="season"
      :expanded="expanded.has(season.number)"
      :selected-key="selected[season.number] ?? null"
      :check-of="checkOf"
      @toggle-expanded="toggle(season.number)"
      @select-version="emit('select-version', season.number, $event)"
      @rename-version="renaming = { season, version: $event }"
      @download-season="downloadingSeason = season.number"
      @download="download"
      @upload="(target, type, path) => emit('upload', target, type, path)"
      @move="moving = { season, collection: $event }"
      @probe="emit('probe', $event)"
      @reidentify="emit('reidentify', $event)"
      @edit="(col, s, e) => emit('edit', col, s, e)"
      @changed="emit('changed')"
    />

    <SeasonDownloadModal
      v-if="downloadingSeason != null && seriesId != null"
      :series-id="seriesId"
      :series-title="seriesTitle"
      :season="downloadingSeason"
      :versions="versions"
      :initial-choices="selected"
      @close="downloadingSeason = null"
    />

    <RenameVersionModal
      v-if="renaming && seriesId != null"
      :series-id="seriesId"
      :season="renaming.season.number"
      :season-name="renaming.season.name"
      :version="renaming.version"
      @close="renaming = null"
      @renamed="renaming = null; emit('changed')"
    />

    <MoveToVersionModal
      v-if="moving"
      :collection="moving.collection"
      :context="moving.season.name"
      :versions="moving.season.versions?.versions ?? []"
      @close="moving = null"
      @moved="moving = null; emit('changed')"
    />
  </div>
</template>

<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { UploadCloud } from 'lucide-vue-next'
import { apiUrl } from '../../config'
import type { CatalogSeries, TelegramCollection } from '../../api/cinegram'
import type { SeasonVersions, SeriesVersion } from '../../api/versions'
import type { UploadedFileCheck } from '../../api/titles'
import { useNotifications, viewInTransfers } from '../../composables/useNotifications'
import { useSystemStatus } from '../../composables/useSystemStatus'
import { useDownloadActivity } from '../../composables/useDownloadActivity'
import SeasonPanel from './SeasonPanel.vue'
import RenameVersionModal from './RenameVersionModal.vue'
import MoveToVersionModal from './MoveToVersionModal.vue'
import SeasonDownloadModal from '../item-detail/SeasonDownloadModal.vue'
import type { MergedSeason } from './MergedSeason'

/**
 * The seasons of a series, one section per season number merging Jellyfin and the catalogue. The
 * first season with content starts expanded; episodes render only for expanded seasons.
 */
const props = defineProps<{
  seriesId: number | null
  seriesTitle: string | null
  catalog: CatalogSeries | null
  jellyfin: any | null
  versions: SeasonVersions[] | null
  selected: Record<number, string>
  /** False while the catalogue or Jellyfin are still loading, so the first expansion waits for both. */
  ready: boolean
  checkOf: (source: any) => UploadedFileCheck | undefined
}>()

const emit = defineEmits<{
  'select-version': [season: number, key: string]
  download: [collection: TelegramCollection]
  upload: [target: any, mediaType: string, forcePath?: string]
  probe: [collection: TelegramCollection]
  reidentify: [collection: TelegramCollection]
  edit: [collection: TelegramCollection, season: number, episode: number | null]
  changed: []
}>()

const notify = useNotifications()
const { refresh: refreshStatus } = useSystemStatus()
const activity = useDownloadActivity()

const seasons = computed((): MergedSeason[] => {
  const byNumber = new Map<number, MergedSeason>()
  const entry = (n: number) => {
    let s = byNumber.get(n)
    if (!s) {
      s = { number: n, name: n === 0 ? 'Specials' : `Season ${n}`, jellyfin: null, catalog: null, versions: null }
      byNumber.set(n, s)
    }
    return s
  }
  for (const jf of (props.jellyfin?.seasons ?? []) as any[]) {
    const s = entry(jf.IndexNumber ?? 0)
    s.jellyfin = jf
    if (jf.Name) s.name = jf.Name
  }
  for (const season of props.catalog?.seasons ?? []) entry(season.season_number).catalog = season
  for (const v of props.versions ?? []) entry(v.season).versions = v
  return [...byNumber.values()].sort((a, b) => (a.number === 0 ? 1 : b.number === 0 ? -1 : a.number - b.number))
})

const hasContent = (s: MergedSeason) =>
  !!(s.jellyfin?.episodes?.length || s.catalog?.collections.length || s.catalog?.episodes.some(e => e.collections.length))

const expanded = ref(new Set<number>())
let expandedOnce = false
watch(() => [props.ready, seasons.value.length] as const, ([ready]) => {
  if (expandedOnce || !ready || !seasons.value.length) return
  expandedOnce = true
  const first = seasons.value.find(hasContent)
  expanded.value = first ? new Set([first.number]) : new Set()
}, { immediate: true })

const toggle = (n: number) => {
  const next = new Set(expanded.value)
  if (next.has(n)) next.delete(n)
  else next.add(n)
  expanded.value = next
}

const countLabel = computed(() => {
  const list = seasons.value.filter(s => s.number > 0)
  const jfEpisodes = list.reduce((n, s) => n + (s.jellyfin?.episodes?.length ?? 0), 0)
  const parts = [`${list.length} ${list.length === 1 ? 'season' : 'seasons'}`]
  if (props.jellyfin) parts.push(`${jfEpisodes} ${jfEpisodes === 1 ? 'episode' : 'episodes'} in Jellyfin`)
  if (seasons.value.some(s => s.number === 0)) parts.push('specials')
  return parts.join(', ')
})

const downloadingSeason = ref<number | null>(null)
const renaming = ref<{ season: MergedSeason; version: SeriesVersion } | null>(null)
const moving = ref<{ season: MergedSeason; collection: TelegramCollection } | null>(null)

const download = async (collections: TelegramCollection[]) => {
  if (collections.length === 1) {
    emit('download', collections[0]!)
    return
  }
  let queued = 0
  try {
    for (const col of collections) {
      const res = await fetch(`${apiUrl}/downloads/enqueue/collection/${col.id}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name_suffix: col.notes || null })
      })
      if (!res.ok) throw new Error(`Enqueue failed (${res.status})`)
      if ((await res.json()).status !== 'ignored') queued++
    }
    notify.success(`Queued ${queued} of ${collections.length} parts.`, viewInTransfers)
  } catch (err) {
    console.error(err)
    notify.error('Error adding download.')
  } finally {
    refreshStatus()
    activity?.refresh()
  }
}
</script>

<style scoped src="../item-detail/buttons.css"></style>
<style scoped>
.series-seasons {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}
.seasons-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
}
.seasons-count {
  margin: 0;
  color: var(--on-surface-variant);
  font-size: 0.9rem;
}

@media (max-width: 768px) {
  .seasons-bar .glass-button {
    min-height: 44px;
  }
}
</style>
