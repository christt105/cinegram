<template>
  <section class="season-block" :aria-labelledby="headingId">
    <div class="season-bar">
      <h3 :id="headingId" class="season-heading">
        <button type="button" class="season-toggle" :aria-expanded="expanded" :aria-controls="contentId" @click="emit('toggle-expanded')">
          <ChevronDown v-if="expanded" :size="20" class="season-chevron" aria-hidden="true" />
          <ChevronRight v-else :size="20" class="season-chevron" aria-hidden="true" />
          {{ season.name }}
        </button>
      </h3>
      <div class="season-actions">
        <button
          v-if="season.catalog"
          type="button"
          class="glass-button send-button"
          :disabled="sendingPreview"
          title="Send season Info & Files to Telegram"
          :aria-label="`Send ${season.name} to Telegram`"
          @click="sendSeasonPreview"
        >
          <LoaderCircle v-if="sendingPreview" :size="16" class="spinning" aria-hidden="true" />
          <Send v-else :size="16" aria-hidden="true" />
          <span>{{ sendingPreview ? 'Sending...' : 'Send' }}</span>
        </button>
        <button v-if="season.jellyfin" type="button" class="glass-button" @click="emit('upload', season.jellyfin, 'series')">
          <UploadCloud :size="16" aria-hidden="true" /> Upload Season<span class="sr-only">: {{ season.name }}</span>
        </button>
        <button v-if="versions.length" type="button" class="glass-button primary" @click="emit('download-season')">
          <DownloadCloud :size="16" aria-hidden="true" /> Download Season<span class="sr-only">: {{ season.name }}</span>
        </button>
      </div>
    </div>

    <ul class="season-facts" :aria-label="`${season.name} summary`">
      <li v-if="coverage">
        <MonitorPlay :size="14" aria-hidden="true" />
        <template v-if="season.number === 0">{{ coverage.total }} in Jellyfin, {{ coverage.copied }} with a copy (specials, not counted)</template>
        <template v-else>Copy {{ coverage.copied }}/{{ coverage.total }} of the Jellyfin episodes</template>
      </li>
      <li v-if="telegramSize">
        <Send :size="14" aria-hidden="true" /> {{ formatSize(telegramSize) }} on Telegram
      </li>
      <li v-else>
        <CircleSlash :size="14" aria-hidden="true" /> Nothing on Telegram
      </li>
    </ul>

    <div v-if="versions.length" class="version-chips" role="group" :aria-label="`Versions of ${season.name}`">
      <span v-for="v in versions" :key="v.key" class="version-chip" :class="{ selected: v.key === selectedKey }">
        <button type="button" class="chip-main" :aria-pressed="v.key === selectedKey" @click="emit('select-version', v.key)">
          <span class="chip-label">{{ v.label }}</span>
          <span class="chip-facts">
            {{ v.kind === 'pack' ? 'Season pack' : `${v.episodes.length} ${v.episodes.length === 1 ? 'episode' : 'episodes'}` }}
            · {{ formatSize(v.size_bytes) }}
            <template v-if="v.manual"> · manual</template>
            <template v-if="v.duplicate_count > 0"> · {{ v.duplicate_count }} {{ v.duplicate_count === 1 ? 'duplicate' : 'duplicates' }}</template>
          </span>
        </button>
        <ActionMenu :label="`More actions for version ${v.label}`" small :items="chipItems(v)" />
      </span>
    </div>

    <div v-if="expanded" :id="contentId" class="season-content">
      <label v-if="season.catalog" class="season-setting" title="Non-official numbering: cinegram writes local .nfo files for this season instead of relying on Jellyfin's online providers">
        <input type="checkbox" :checked="season.catalog.local_metadata" @change="toggleLocalMetadata" />
        Local metadata (non-official)
      </label>

      <div v-if="packs.length" class="packs">
        <h4 class="packs-heading"><Package :size="16" aria-hidden="true" /> Season packs</h4>
        <ul class="tg-list">
          <VersionCollectionRow
            v-for="p in packs"
            :key="p.collection.id"
            :collection="p.collection"
            :version-label="p.label"
            :context="`${season.name} pack`"
            show-download
            @download="emit('download', [p.collection])"
            @probe="emit('probe', p.collection)"
            @reidentify="emit('reidentify', p.collection)"
            @edit="emit('edit', p.collection, season.number, null)"
            @changed="emit('changed')"
          />
        </ul>
      </div>

      <ul v-if="rows.length" class="episode-list">
        <EpisodeRow
          v-for="row in rows"
          :key="row.key"
          :season-number="season.number"
          :number="row.number"
          :jellyfin-episode="row.jellyfin"
          :catalog-episode="row.catalog"
          :in-jellyfin="!!season.jellyfin"
          :versions="versions"
          :selected-key="selectedKey"
          :editable-title="!!season.catalog?.local_metadata"
          :check-of="checkOf"
          @rename="row.catalog && updateEpisodeTitle(row.catalog, $event)"
          @download="emit('download', $event)"
          @upload="(target, type, path) => emit('upload', target, type, path)"
          @move="emit('move', $event)"
          @probe="emit('probe', $event)"
          @reidentify="emit('reidentify', $event)"
          @edit="emit('edit', $event, season.number, row.number)"
          @changed="emit('changed')"
        />
      </ul>
      <p v-else-if="!packs.length" class="empty-line">No episodes.</p>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed, ref, useId } from 'vue'
import {
  ChevronDown, ChevronRight, CircleSlash, DownloadCloud, LoaderCircle, MonitorPlay, Package, PencilLine, Send, UploadCloud
} from 'lucide-vue-next'
import { apiUrl } from '../../config'
import type { CatalogEpisode, CatalogSeason, TelegramCollection } from '../../api/cinegram'
import type { SeriesVersion } from '../../api/versions'
import type { UploadedFileCheck } from '../../api/titles'
import { totalSize } from '../../utils/catalog'
import { formatSize } from '../../utils/format'
import { useNotifications } from '../../composables/useNotifications'
import ActionMenu from '../menu/ActionMenu.vue'
import type { MenuItem } from '../menu/menuItem'
import EpisodeRow from './EpisodeRow.vue'
import VersionCollectionRow from './VersionCollectionRow.vue'
import type { MergedSeason } from './MergedSeason'

/**
 * One season of a series, merging Jellyfin and the catalogue: copy coverage, size on Telegram,
 * version chips, and when expanded its season packs and episodes.
 */
const props = defineProps<{
  seriesId: number
  season: MergedSeason
  expanded: boolean
  selectedKey: string | null
  checkOf: (source: any) => UploadedFileCheck | undefined
}>()

const emit = defineEmits<{
  'toggle-expanded': []
  'select-version': [key: string]
  'rename-version': [version: SeriesVersion]
  'download-season': []
  download: [collections: TelegramCollection[]]
  upload: [target: any, mediaType: string, forcePath?: string]
  move: [collection: TelegramCollection]
  probe: [collection: TelegramCollection]
  reidentify: [collection: TelegramCollection]
  edit: [collection: TelegramCollection, season: number, episode: number | null]
  changed: []
}>()

const notify = useNotifications()
const headingId = useId()
const contentId = useId()

const versions = computed((): SeriesVersion[] => props.season.versions?.versions ?? [])

const chipItems = (v: SeriesVersion): MenuItem[] => [
  { label: 'Rename version', icon: PencilLine, onSelect: () => emit('rename-version', v) },
]

const catalogCollections = (season: CatalogSeason | null): TelegramCollection[] =>
  season ? [...season.collections, ...season.episodes.flatMap(e => e.collections)] : []

const telegramSize = computed(() => totalSize(catalogCollections(props.season.catalog)))

const coverage = computed(() => {
  const jf = props.season.jellyfin
  if (!jf?.episodes?.length) return null
  const catalog = props.season.catalog
  const hasPack = !!catalog?.collections.some(c => c.files?.length)
  const backed = new Set((catalog?.episodes ?? []).filter(e => e.collections.some(c => c.files?.length)).map(e => e.episode_number))
  const copied = (jf.episodes as any[]).filter(ep => {
    if (hasPack || backed.has(ep.IndexNumber)) return true
    const sources: any[] = ep.MediaSources?.length ? ep.MediaSources : [ep]
    return sources.some(ms => {
      const check = props.checkOf(ms)
      return check?.uploaded || check?.size_match
    })
  }).length
  return { copied, total: jf.episodes.length }
})

const packs = computed(() => {
  const byId = new Map((props.season.catalog?.collections ?? []).map(c => [c.id, c]))
  const list: { collection: TelegramCollection; label: string }[] = []
  for (const v of versions.value) {
    if (v.kind !== 'pack') continue
    for (const vc of v.collections) {
      const collection = byId.get(vc.id)
      if (collection) {
        byId.delete(vc.id)
        list.push({ collection, label: v.label })
      }
    }
  }
  for (const collection of byId.values()) list.push({ collection, label: collection.quality || 'Season pack' })
  return list
})

const rows = computed(() => {
  const catalogByNumber = new Map((props.season.catalog?.episodes ?? []).map(e => [e.episode_number, e]))
  const used = new Set<number>()
  const list: { key: string; number: number; jellyfin: any | null; catalog: CatalogEpisode | null }[] = []
  for (const ep of (props.season.jellyfin?.episodes ?? []) as any[]) {
    const number: number = ep.IndexNumber ?? 0
    const catalog = used.has(number) ? null : catalogByNumber.get(number) ?? null
    used.add(number)
    list.push({ key: `jf-${ep.Id}`, number, jellyfin: ep, catalog })
  }
  for (const [number, catalog] of catalogByNumber) {
    if (!used.has(number)) list.push({ key: `tg-${catalog.id}`, number, jellyfin: null, catalog })
  }
  return list.sort((a, b) => a.number - b.number)
})

const seasonPath = () => `${apiUrl}/series/${props.seriesId}/seasons/${props.season.number}`

const toggleLocalMetadata = async () => {
  const season = props.season.catalog
  if (!season) return
  const previous = season.local_metadata
  season.local_metadata = !previous
  try {
    const res = await fetch(seasonPath(), {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ local_metadata: season.local_metadata })
    })
    if (!res.ok) throw new Error('Request failed')
  } catch (err) {
    console.error(err)
    season.local_metadata = previous
    notify.error('Error updating season.')
  }
}

const updateEpisodeTitle = async (ep: CatalogEpisode, newTitle: string) => {
  const previous = ep.title
  ep.title = newTitle
  try {
    const res = await fetch(`${seasonPath()}/episodes/${ep.episode_number}`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ title: newTitle })
    })
    if (!res.ok) throw new Error('Request failed')
  } catch (err) {
    console.error(err)
    ep.title = previous
    notify.error('Error updating episode title.')
  }
}

const sendingPreview = ref(false)

const sendSeasonPreview = async () => {
  sendingPreview.value = true
  try {
    const res = await fetch(`${apiUrl}/preview/series/${props.seriesId}/season/${props.season.number}`, { method: 'POST' })
    if (res.ok) {
      notify.success('Season preview sent to Telegram!')
    } else {
      const err = await res.text()
      notify.error('Error sending season preview: ' + err)
    }
  } catch (err) {
    console.error(err)
    notify.error('Connection error.')
  } finally {
    sendingPreview.value = false
  }
}
</script>

<style scoped src="../item-detail/buttons.css"></style>
<style scoped>
.season-block {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  padding: 1rem 1.25rem;
  border-radius: 12px;
  background: rgba(255, 255, 255, 0.02);
  border: 1px solid var(--glass-border);
}
.season-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
}
.season-heading {
  flex: 1 1 auto;
  margin: 0;
  font-size: 1.3rem;
}
.season-toggle {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  width: 100%;
  min-height: 44px;
  padding: 0;
  border: none;
  border-radius: var(--r-lg);
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.season-chevron {
  flex-shrink: 0;
  color: #a1a1aa;
}
.season-actions {
  display: flex;
  gap: 0.5rem;
  flex-wrap: wrap;
  align-items: center;
}
.send-button {
  background: rgba(214, 186, 255, 0.14);
  border-color: rgba(214, 186, 255, 0.3);
  color: #d6baff;
}
.season-facts {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem 1.25rem;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}
.season-facts li {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
}
.version-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}
.version-chip {
  display: inline-flex;
  align-items: center;
  gap: 0.25rem;
  max-width: 100%;
  padding-right: 0.25rem;
  border-radius: var(--r-xl);
  border: 1px solid rgba(255, 255, 255, 0.14);
  background: rgba(255, 255, 255, 0.03);
}
.version-chip.selected {
  border-color: var(--jellyfin-blue);
  background: rgba(0, 164, 220, 0.12);
}
.chip-main {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 2px;
  min-height: 44px;
  min-width: 0;
  padding: 0.35rem 0.4rem 0.35rem 0.75rem;
  border: none;
  border-radius: var(--r-xl);
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.chip-label {
  font-weight: 600;
  font-size: 0.9rem;
}
.chip-facts {
  font-size: 0.75rem;
  color: var(--on-surface-variant);
  font-variant-numeric: tabular-nums;
}
.season-content {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}
.season-setting {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  width: fit-content;
  min-height: 36px;
  padding: 0.3rem 0.75rem;
  border: 1px solid rgba(255, 255, 255, 0.1);
  border-radius: var(--r-lg);
  font-size: 0.8rem;
  color: #d1d5db;
  cursor: pointer;
}
.season-setting input {
  width: 15px;
  height: 15px;
  accent-color: var(--jellyfin-blue);
}
.packs-heading {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  margin: 0 0 0.5rem;
  font-size: 1rem;
  color: #4ade80;
}
.tg-list,
.episode-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}
.empty-line {
  margin: 0;
  color: var(--on-surface-variant);
}
.spinning {
  animation: spin 1s linear infinite;
}

@media (prefers-reduced-motion: reduce) {
  .spinning { animation: none; }
}

@media (max-width: 768px) {
  .season-block {
    padding: 0.85rem 0.6rem;
  }
  .season-actions {
    width: 100%;
  }
  .season-actions .glass-button {
    min-height: 44px;
    flex: 1 1 auto;
    justify-content: center;
  }
}
</style>
