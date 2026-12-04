<template>
  <div class="title-page" :class="{ selecting: selectingCollectionId !== null }">
    <div class="header-nav">
      <BackButton :fallback="mediaType === 'tv' ? '/series' : '/movies'" />
    </div>

    <div v-if="loadingInfo" class="loading-state" role="status">Loading...</div>
    <div v-else-if="infoError" class="error-state" role="alert">{{ infoError }}</div>
    <div v-else-if="info" class="title-content">
      <TitleHeader :info="info" :poster="poster" :status="statusLine" :admin-items="adminItems" :compact="isPhone">
        <TitleAbout v-if="!isPhone" :info="info" class="header-about" />
      </TitleHeader>

      <template v-if="mediaType === 'movie'">
        <section v-if="info.jellyfin_id" id="jellyfin" class="title-section" aria-labelledby="jellyfin-heading">
          <h2 id="jellyfin-heading" class="section-heading">
            <MonitorPlay :size="20" aria-hidden="true" /> In Jellyfin
            <span v-if="jellyfinSources.length" class="section-count">{{ countLabel(jellyfinSources.length) }}</span>
          </h2>
          <p v-if="loadingJellyfin" class="empty-line" role="status">Loading Jellyfin versions...</p>
          <p v-else-if="jellyfinError" class="empty-line">{{ jellyfinError }}</p>
          <p v-else-if="!jellyfinSources.length" class="empty-line">Jellyfin has no file for this movie.</p>
          <div v-else class="version-list">
            <JellyfinVersionCard
              v-for="ms in jellyfinSources"
              :key="ms.Id"
              :source="ms"
              :check="checkOf(ms)"
              @upload="uploadItem(jellyfinItem, 'movie', jellyfinSources.length > 1 ? ms.Path : undefined)"
            />
          </div>
        </section>

        <section id="telegram" class="title-section" aria-labelledby="telegram-heading">
          <h2 id="telegram-heading" class="section-heading">
            <Send :size="20" aria-hidden="true" /> On Telegram
            <span v-if="movieCollections.length" class="section-count">{{ countLabel(movieCollections.length) }}</span>
          </h2>
          <p v-if="loadingCatalog" class="empty-line" role="status">Loading Telegram versions...</p>
          <p v-else-if="!movieCollections.length" class="empty-line">No copy on Telegram yet.</p>
          <div v-else class="version-list">
            <TelegramVersionCard
              v-for="col in movieCollections"
              :key="col.id"
              :collection="col"
              :selecting="selectingCollectionId === col.id"
              :selected-file-ids="selectedFileIds"
              @toggle-select="toggleSelectMode(col.id)"
              @toggle-file="toggleFileSelection"
              @download="downloadTarget = col"
              @probe="probeTarget = col"
              @reidentify="reidentifyTarget = col"
              @edit="openEdit(col, null, null)"
              @changed="fetchItem"
            />
          </div>
        </section>
      </template>

      <template v-else>
        <section v-if="info.jellyfin_id" id="jellyfin" class="title-section" aria-labelledby="jellyfin-heading">
          <h2 id="jellyfin-heading" class="section-heading">
            <MonitorPlay :size="20" aria-hidden="true" /> In Jellyfin
          </h2>
          <p v-if="loadingJellyfin" class="empty-line" role="status">Loading Jellyfin seasons...</p>
          <p v-else-if="jellyfinError" class="empty-line">{{ jellyfinError }}</p>
          <p v-else-if="!jellyfinItem?.seasons?.length" class="empty-line">Jellyfin has no episode files for this series.</p>
          <JellyfinSeasons v-else :series="jellyfinItem" :check-of="checkOf" @upload="uploadItem" />
        </section>

        <section id="telegram" class="title-section" aria-labelledby="telegram-heading">
          <h2 id="telegram-heading" class="section-heading">
            <Send :size="20" aria-hidden="true" /> On Telegram
          </h2>
          <p v-if="loadingCatalog" class="empty-line" role="status">Loading Telegram seasons...</p>
          <p v-else-if="!series || !series.seasons?.length" class="empty-line">No copy on Telegram yet.</p>
          <template v-else>
            <SeasonSection
              v-for="season in series.seasons"
              :key="season.id"
              :series-id="String(series.id)"
              :series-title="series.manual_title"
              :season="season"
              :expanded="expandedSeasonIds.has(season.id)"
              :selecting-collection-id="selectingCollectionId"
              :selected-file-ids="selectedFileIds"
              @toggle-expanded="toggleSeasonExpanded(season.id)"
              @toggle-select="toggleSelectMode"
              @toggle-file="toggleFileSelection"
              @download="downloadTarget = $event"
              @probe="probeTarget = $event"
              @reidentify="reidentifyTarget = $event"
              @edit="openEdit"
              @changed="fetchItem"
            />
          </template>
        </section>
      </template>

      <section v-if="isPhone && hasAbout" class="title-section" aria-labelledby="about-heading">
        <h2 id="about-heading" class="section-heading">About</h2>
        <TitleAbout :info="info" />
      </section>
    </div>

    <SelectionBar
      :open="selectingCollectionId !== null"
      :selected-count="selectedFileIds.length"
      :can-move="siblingCollections.length > 0"
      @delete="deleteSelectedFiles"
      @move="showingMoveModal = true"
      @new-collection="showingNewCollectionModal = true"
      @cancel="cancelSelection"
    />

    <DownloadModal v-if="downloadTarget" :collection="downloadTarget" @close="downloadTarget = null" />

    <ProbeModal
      v-if="probeTarget"
      :collection="probeTarget"
      :tmdb-id="catalogItem?.tmdb_id ?? null"
      :tvdb-id="series?.tvdb_id ?? null"
      @close="probeTarget = null"
      @probed="probeTarget = null; fetchItem()"
    />

    <MoveFilesModal
      v-if="showingMoveModal"
      :file-count="selectedFileIds.length"
      :collections="siblingCollections"
      @select="moveTo"
      @close="showingMoveModal = false"
    />

    <NewCollectionModal
      v-if="showingNewCollectionModal"
      :file-count="selectedFileIds.length"
      :create="moveSelectedToNewCollection"
      @close="showingNewCollectionModal = false"
    />

    <EditCollectionModal
      v-if="editTarget"
      :collection="editTarget.collection"
      :type="catalogProps.type"
      :season-number="editTarget.season"
      :episode-number="editTarget.episode"
      :vocabulary="metadataVocabulary"
      @close="editTarget = null"
      @saved="editTarget = null; fetchItem()"
    />

    <PosterModal
      v-if="showingPosterModal"
      :item-path="itemPath"
      :current-poster="catalogItem?.poster_path ?? null"
      :apply="setPoster"
      @close="showingPosterModal = false"
    />

    <ReidentifyItemModal
      v-if="showingReidentifyModal"
      :type="catalogProps.type"
      :title="movie?.title || series?.manual_title || info?.title || ''"
      @select="reidentifyItem"
      @close="showingReidentifyModal = false"
    />

    <ReidentifyCollectionModal
      v-if="reidentifyTarget"
      :collection="reidentifyTarget"
      @close="reidentifyTarget = null"
      @reidentified="reidentifyTarget = null; fetchItem()"
    />
  </div>
</template>

<script setup lang="ts">
import { computed, nextTick, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  CheckCircle, CircleDashed, CircleSlash, Clock, Cloud, FolderSync, HardDriveDownload, Image as ImageIcon,
  LoaderCircle, MonitorPlay, MonitorX, Search, Send, Trash2
} from 'lucide-vue-next'
import {
  fetchMetadataVocabulary, fetchSeriesCoverage, fetchUploadQueue,
  type MetadataVocabulary, type QueuedUpload, type SeriesCoverage, type TelegramCollection
} from '../api/cinegram'
import { checkUploadedFiles, fetchTitle, titlePath, TitleNotFoundError, type TitleInfo, type TitleMediaType, type UploadedFileCheck } from '../api/titles'
import { fetchItemDetails } from '../api/jellyfin'
import { collectionsOf } from '../utils/catalog'
import { useCatalogItem } from '../composables/useCatalogItem'
import { useFileSelection } from '../composables/useFileSelection'
import { provideDownloadActivity } from '../composables/useDownloadActivity'
import { useCollectionActions } from '../composables/useCollectionActions'
import { useJellyfinUpload } from '../composables/useJellyfinUpload'
import { useSystemStatus } from '../composables/useSystemStatus'
import { useIsPhone } from '../composables/useIsPhone'
import BackButton from '../components/BackButton.vue'
import TitleHeader from '../components/title/TitleHeader.vue'
import TitleAbout from '../components/title/TitleAbout.vue'
import JellyfinVersionCard from '../components/title/JellyfinVersionCard.vue'
import TelegramVersionCard from '../components/title/TelegramVersionCard.vue'
import JellyfinSeasons from '../components/title/JellyfinSeasons.vue'
import type { TitleStatus } from '../components/title/TitleStatus'
import type { MenuItem } from '../components/menu/menuItem'
import SeasonSection from '../components/item-detail/SeasonSection.vue'
import SelectionBar from '../components/item-detail/SelectionBar.vue'
import DownloadModal from '../components/item-detail/DownloadModal.vue'
import ProbeModal from '../components/item-detail/ProbeModal.vue'
import MoveFilesModal from '../components/item-detail/MoveFilesModal.vue'
import NewCollectionModal from '../components/item-detail/NewCollectionModal.vue'
import EditCollectionModal from '../components/item-detail/EditCollectionModal.vue'
import PosterModal from '../components/item-detail/PosterModal.vue'
import ReidentifyItemModal from '../components/item-detail/ReidentifyItemModal.vue'
import ReidentifyCollectionModal from '../components/item-detail/ReidentifyCollectionModal.vue'

const props = defineProps<{
  mediaType: TitleMediaType
  tmdbId: string
}>()

const route = useRoute()
const router = useRouter()
const isPhone = useIsPhone()
const activity = provideDownloadActivity()
const { status: systemStatus } = useSystemStatus()

const info = ref<TitleInfo | null>(null)
const loadingInfo = ref(true)
const infoError = ref<string | null>(null)

const catalogProps = reactive({ type: props.mediaType === 'movie' ? 'movies' : 'series', id: '' })
const {
  item: catalogItem,
  movie,
  series,
  itemPath,
  matchingWithJellyfin,
  fetchItem: fetchCatalogItem,
  reidentify,
  setPoster,
  matchWithJellyfin,
  deleteItem
} = useCatalogItem(catalogProps, { findJellyfinItem: false })
const loadingCatalog = ref(false)

const fetchItem = async () => {
  if (!catalogProps.id) return
  await fetchCatalogItem()
}

const {
  selectingCollectionId,
  selectedFileIds,
  toggleSelectMode,
  toggleFileSelection,
  cancelSelection,
  siblingCollections,
  deleteSelectedFiles,
  moveSelectedFiles,
  moveSelectedToNewCollection
} = useFileSelection(movie, series, fetchItem)

const jellyfinItem = ref<any>(null)
const loadingJellyfin = ref(false)
const jellyfinError = ref<string | null>(null)
const { uploadItem } = useJellyfinUpload(jellyfinItem)

const checks = ref<Map<string, UploadedFileCheck>>(new Map())
const coverage = ref<SeriesCoverage | null>(null)
const uploads = ref<QueuedUpload[]>([])

const fileNameOf = (path: string | null | undefined) => (path ? path.split(/[\\/]/).pop() || '' : '')
const checkKey = (name: string, size: number | null | undefined) => `${name}|${size ?? ''}`
const checkOf = (source: any) => checks.value.get(checkKey(fileNameOf(source?.Path), source?.Size))

const jellyfinSources = computed((): any[] => jellyfinItem.value?.MediaSources ?? [])
const movieCollections = computed(() => movie.value?.collections ?? [])
const countLabel = (n: number) => `${n} ${n === 1 ? 'version' : 'versions'}`

const poster = computed(() => {
  const own = catalogItem.value?.poster_path
  const ownUrl = own ? (own.startsWith('/') ? `https://image.tmdb.org/t/p/w500${own}` : own) : null
  if (info.value?.source === 'tmdb' && ownUrl) return ownUrl
  return info.value?.poster_url || ownUrl
})

const hasAbout = computed(() => {
  const i = info.value
  if (!i) return false
  return !!(i.overview || i.tagline || i.cast.length || i.directors?.length || i.creators?.length || i.studios?.length || i.networks?.length)
})

const loadJellyfin = async (jellyfinId: string) => {
  loadingJellyfin.value = true
  jellyfinError.value = null
  try {
    const data = await fetchItemDetails(jellyfinId, props.mediaType === 'movie' ? 'movie' : 'series')
    if (data.MediaSources) {
      const seen = new Set<string>()
      data.MediaSources = data.MediaSources.filter((ms: any) => {
        if (seen.has(ms.Path)) return false
        seen.add(ms.Path)
        return true
      })
    }
    if (data.seasons) {
      data.seasons.sort((a: any, b: any) => (a.IndexNumber || 0) - (b.IndexNumber || 0))
      for (const s of data.seasons) s.episodes?.sort((a: any, b: any) => (a.IndexNumber || 0) - (b.IndexNumber || 0))
    }
    jellyfinItem.value = data
    loadChecks(data)
  } catch (err) {
    console.error(err)
    jellyfinError.value = 'Could not load this title from Jellyfin.'
  } finally {
    loadingJellyfin.value = false
  }
}

const loadChecks = async (data: any) => {
  const sources: any[] = props.mediaType === 'movie'
    ? data.MediaSources ?? []
    : (data.seasons ?? []).flatMap((s: any) => (s.episodes ?? []).flatMap((ep: any) => ep.MediaSources?.length ? ep.MediaSources : [ep]))
  const files = sources
    .map(ms => ({ name: fileNameOf(ms.Path), size: typeof ms.Size === 'number' ? ms.Size : null }))
    .filter(f => f.name)
  if (!files.length) return
  try {
    const result = await checkUploadedFiles(props.mediaType, props.tmdbId, files)
    checks.value = new Map(result.map(c => [checkKey(c.name, c.size), c]))
  } catch (err) {
    console.error(err)
  }
}

const loadCoverage = async () => {
  if (props.mediaType !== 'tv') return
  try {
    const list = await fetchSeriesCoverage()
    const tmdb = Number(props.tmdbId)
    coverage.value = list.find(c => c.tmdb_id === tmdb || (info.value?.jellyfin_id != null && c.jellyfin_id === info.value.jellyfin_id)) ?? null
  } catch (err) {
    console.error(err)
  }
}

const loadUploads = async () => {
  try {
    uploads.value = await fetchUploadQueue()
  } catch (err) {
    console.error(err)
  }
}

const scrollToHash = async () => {
  if (!route.hash) return
  await nextTick()
  document.getElementById(route.hash.slice(1))?.scrollIntoView({ block: 'start' })
}

const load = async () => {
  loadingInfo.value = true
  infoError.value = null
  info.value = null
  jellyfinItem.value = null
  checks.value = new Map()
  coverage.value = null
  try {
    info.value = await fetchTitle(props.mediaType, props.tmdbId)
  } catch (err) {
    console.error(err)
    infoError.value = err instanceof TitleNotFoundError
      ? 'Neither Jellyfin nor TMDB knows this title.'
      : 'Could not load this title. TMDB may be unreachable; try again later.'
    loadingInfo.value = false
    return
  }
  loadingInfo.value = false

  const catalogId = props.mediaType === 'movie' ? info.value.movie_id : info.value.series_id
  catalogProps.id = catalogId != null ? String(catalogId) : ''
  movie.value = null
  series.value = null
  const waits: Promise<unknown>[] = [loadUploads(), loadCoverage()]
  if (catalogProps.id) {
    loadingCatalog.value = true
    waits.push(fetchItem().finally(() => { loadingCatalog.value = false }))
  }
  if (info.value.jellyfin_id) waits.push(loadJellyfin(info.value.jellyfin_id))
  await Promise.all(waits)
  scrollToHash()
}

watch(() => [props.mediaType, props.tmdbId], load, { immediate: true })

watch(() => catalogItem.value?.tmdb_id, (tmdbId) => {
  if (tmdbId != null && String(tmdbId) !== props.tmdbId) router.replace(titlePath(props.mediaType, tmdbId))
})

watch(
  () => {
    const u = systemStatus.value?.uploads
    return u ? `${u.running}/${u.queued}` : ''
  },
  (now, before) => {
    if (before && now !== before) {
      loadUploads()
      loadCoverage()
    }
  },
)

const expandedSeasonIds = ref(new Set<number>())
const toggleSeasonExpanded = (seasonId: number) => {
  const next = new Set(expandedSeasonIds.value)
  if (next.has(seasonId)) next.delete(seasonId)
  else next.add(seasonId)
  expandedSeasonIds.value = next
}
watch(series, (data, previous) => {
  if (previous || !data?.seasons) return
  const latest = data.seasons[data.seasons.length - 1]
  expandedSeasonIds.value = latest ? new Set([latest.id]) : new Set()
})

const metadataVocabulary = ref<MetadataVocabulary>({ qualities: [], codecs: [], languages: {} })
fetchMetadataVocabulary().then(v => { metadataVocabulary.value = v }).catch(err => console.error('Failed to load metadata vocabulary', err))

const downloadTarget = ref<TelegramCollection | null>(null)
const probeTarget = ref<TelegramCollection | null>(null)
const reidentifyTarget = ref<TelegramCollection | null>(null)
const editTarget = ref<{ collection: TelegramCollection; season: number | null; episode: number | null } | null>(null)
const showingMoveModal = ref(false)
const showingNewCollectionModal = ref(false)
const showingPosterModal = ref(false)
const showingReidentifyModal = ref(false)

const openEdit = (collection: TelegramCollection, season: number | null, episode: number | null) => {
  editTarget.value = { collection, season, episode }
}

const moveTo = async (collectionId: number) => {
  if (await moveSelectedFiles(collectionId)) showingMoveModal.value = false
}

const reidentifyItem = (tmdbId: number) => {
  showingReidentifyModal.value = false
  reidentify(tmdbId)
}

const { sendingPreview, sendCollectionPreview } = useCollectionActions(() => fetchItem())

const adminItems = computed((): MenuItem[] => {
  if (!catalogItem.value) return []
  const items: MenuItem[] = [
    { label: 'Re-identify (TMDB ID)', icon: Search, onSelect: () => { showingReidentifyModal.value = true } },
  ]
  if (props.mediaType === 'tv') {
    items.push({
      label: matchingWithJellyfin.value ? 'Matching…' : 'Match with Jellyfin',
      icon: FolderSync,
      disabled: matchingWithJellyfin.value,
      onSelect: () => matchWithJellyfin(),
    })
  }
  const only = movieCollections.value.length === 1 ? movieCollections.value[0] : null
  if (only) {
    items.push({
      label: sendingPreview.value === only.id ? 'Sending…' : 'Send to Telegram',
      icon: Send,
      disabled: sendingPreview.value === only.id,
      onSelect: () => sendCollectionPreview(only.id),
    })
  }
  items.push(
    { label: 'Change Poster', icon: ImageIcon, onSelect: () => { showingPosterModal.value = true } },
    { label: 'Delete All', icon: Trash2, danger: true, onSelect: () => deleteItem() },
  )
  return items
})

const titleCollections = computed(() => (catalogItem.value ? collectionsOf(catalogItem.value) : []))

const telegramStatus = computed((): TitleStatus => {
  const backedUp: TitleStatus = { text: 'Backed up', tone: 'good', icon: CheckCircle }
  const none: TitleStatus = { text: 'No copy on Telegram', tone: 'none', icon: CircleSlash }
  const partial = (n: number, m: number): TitleStatus => ({ text: `Partial ${n}/${m}`, tone: 'partial', icon: CircleDashed })

  if (props.mediaType === 'tv') {
    const c = coverage.value
    if (c && c.episodes_total > 0) {
      if (c.episodes_backed >= c.episodes_total) return backedUp
      return c.episodes_backed > 0 ? partial(c.episodes_backed, c.episodes_total) : none
    }
    const seasons = series.value?.seasons ?? []
    const backed = seasons
      .filter(s => s.season_number > 0)
      .reduce((n, s) => n + (s.collections?.length ? s.episodes.length || 1 : s.episodes.filter(e => e.collections?.length).length), 0)
    if (!backed) return none
    const total = info.value?.episodes ?? 0
    return total > backed ? partial(backed, total) : backedUp
  }

  if (!movieCollections.value.length) return none
  const sources = jellyfinSources.value
  if (sources.length > 1 && checks.value.size) {
    const copied = sources.filter(ms => {
      const check = checkOf(ms)
      return check?.uploaded || check?.size_match
    }).length
    if (copied > 0 && copied < sources.length) return partial(copied, sources.length)
  }
  return backedUp
})

const statusLine = computed((): TitleStatus[] => {
  const i = info.value
  if (!i) return []
  const list: TitleStatus[] = [
    i.jellyfin_id
      ? { text: 'In Jellyfin', tone: 'info', icon: MonitorPlay }
      : { text: 'Not in Jellyfin', tone: 'none', icon: MonitorX },
    telegramStatus.value,
  ]
  if (titleCollections.value.some(c => c.local_path)) list.push({ text: 'On disk', tone: 'good', icon: HardDriveDownload })

  const downloads = titleCollections.value
    .map(c => activity.byCollection.value.get(c.id))
    .filter(t => t && (t.status === 'pending' || t.status === 'downloading'))
  if (downloads.some(t => t!.status === 'downloading')) list.push({ text: 'Downloading', tone: 'active', icon: LoaderCircle })
  else if (downloads.length) list.push({ text: 'In download queue', tone: 'active', icon: Clock })

  const uploadType = props.mediaType === 'movie' ? 'movie' : 'series'
  const tmdb = Number(props.tmdbId)
  const titleUploads = uploads.value.filter(u =>
    (u.tmdb_id === tmdb && u.media_type === uploadType) || (i.jellyfin_id != null && u.jellyfin_id === i.jellyfin_id))
  if (titleUploads.some(u => u.status === 'uploading')) list.push({ text: 'Uploading', tone: 'active', icon: Cloud })
  else if (titleUploads.some(u => u.status === 'pending')) list.push({ text: 'In upload queue', tone: 'active', icon: Clock })
  return list
})
</script>

<style scoped>
.title-page {
  padding: 2rem;
  max-width: 1100px;
  margin: 0 auto;
  overflow-wrap: anywhere;
}
.title-page.selecting {
  padding-bottom: 7rem;
}
.header-nav {
  margin-bottom: 1.5rem;
}
.header-about {
  margin-top: 0.75rem;
}
.title-section {
  margin-bottom: 2.25rem;
  scroll-margin-top: 1rem;
}
.section-heading {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  flex-wrap: wrap;
  margin: 0 0 1rem;
  font-size: 1.5rem;
  font-weight: 700;
  letter-spacing: -0.01em;
}
.section-count {
  font-size: 0.9rem;
  font-weight: 500;
  color: var(--on-surface-variant);
}
.version-list {
  display: flex;
  flex-direction: column;
  gap: 0.9rem;
}
.empty-line {
  margin: 0;
  color: var(--on-surface-variant);
}
.error-state {
  padding: 1rem;
  color: var(--error);
}

@media (max-width: 768px) {
  .title-page {
    padding: 0.25rem 0 1rem;
    overflow-x: clip;
  }
  .title-page.selecting {
    padding-bottom: 11rem;
  }
  .header-nav {
    margin-bottom: 0.75rem;
  }
  .title-section {
    margin-bottom: 1.75rem;
  }
  .section-heading {
    font-size: 1.25rem;
    margin-bottom: 0.75rem;
  }
}
</style>
