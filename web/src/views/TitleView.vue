<template>
  <div class="title-page" :class="{ selecting: selectingCollectionId !== null }">
    <div class="header-nav">
      <BackButton :fallback="mediaType === 'tv' ? '/series' : '/movies'" />
    </div>

    <div v-if="loadingInfo" class="loading-state" role="status">Loading...</div>
    <div v-else-if="infoError" class="error-state" role="alert">{{ infoError }}</div>
    <div v-else-if="info" class="title-content">
      <TitleHeader :info="info" :poster="poster" :status="statusLine" :admin-items="adminItems" :compact="isPhone">
        <template v-if="mediaType === 'tv' && seriesVersions?.some(s => s.versions.length)" #actions>
          <button type="button" class="glass-button primary" @click="downloadingSeries = true">
            <DownloadCloud :size="16" aria-hidden="true" /> Download Series
          </button>
        </template>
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
            <template v-for="ms in jellyfinSources" :key="ms.Id">
              <TelegramVersionCard
                v-if="pairedCollectionOf(ms)"
                :collection="pairedCollectionOf(ms)!"
                :jellyfin-source="ms"
                :check="checkOf(ms)"
                :selecting="selectingCollectionId === pairedCollectionOf(ms)!.id"
                :selected-file-ids="selectedFileIds"
                @toggle-select="toggleSelectMode(pairedCollectionOf(ms)!.id)"
                @toggle-file="toggleFileSelection"
                @download="downloadTarget = pairedCollectionOf(ms)!"
                @probe="probeTarget = pairedCollectionOf(ms)!"
                @reidentify="reidentifyTarget = pairedCollectionOf(ms)!"
                @edit="openEdit(pairedCollectionOf(ms)!, null, null)"
                @changed="reloadCatalog"
              />
              <JellyfinVersionCard
                v-else
                :source="ms"
                :check="checkOf(ms)"
                @upload="uploadItem(jellyfinItem, 'movie', jellyfinSources.length > 1 ? ms.Path : undefined)"
              />
            </template>
          </div>
        </section>

        <section id="telegram" class="title-section" aria-labelledby="telegram-heading">
          <h2 id="telegram-heading" class="section-heading">
            <Send :size="20" aria-hidden="true" /> On Telegram
            <span v-if="movieCollections.length" class="section-count">{{ countLabel(movieCollections.length) }}</span>
          </h2>
          <p v-if="loadingCatalog" class="empty-line" role="status">Loading Telegram versions...</p>
          <p v-else-if="!movieCollections.length" class="empty-line">No copy on Telegram yet.</p>
          <template v-else>
            <p v-if="pairedMovieIds.size" class="empty-line paired-note">
              {{ unpairedMovieCollections.length
                ? `${pairedMovieIds.size} paired with ${pairedMovieIds.size === 1 ? 'its' : 'their'} Jellyfin ${pairedMovieIds.size === 1 ? 'version' : 'versions'} above.`
                : 'Every copy on Telegram is paired with its Jellyfin version above.' }}
            </p>
            <div v-if="unpairedMovieCollections.length" class="version-list">
              <TelegramVersionCard
                v-for="col in unpairedMovieCollections"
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
                @changed="reloadCatalog"
              />
            </div>
          </template>
        </section>
      </template>

      <section v-else id="telegram" class="title-section" aria-labelledby="seasons-heading">
        <h2 id="seasons-heading" class="section-heading">
          <Layers :size="20" aria-hidden="true" /> Seasons
        </h2>
        <p v-if="jellyfinError" class="empty-line">{{ jellyfinError }}</p>
        <p v-if="loadingCatalog || loadingJellyfin" class="empty-line" role="status">Loading seasons...</p>
        <p v-else-if="!hasSeasons" class="empty-line">Neither Jellyfin nor Telegram has episodes of this series.</p>
        <SeriesSeasons
          v-if="hasSeasons"
          :series-id="series?.id ?? null"
          :series-title="series?.manual_title ?? info.title"
          :catalog="series"
          :jellyfin="jellyfinItem"
          :versions="seriesVersions"
          :selected="selectedVersions"
          :ready="!loadingCatalog && !loadingJellyfin"
          :check-of="checkOf"
          @select-version="selectVersion"
          @download="downloadTarget = $event"
          @upload="uploadItem"
          @probe="probeTarget = $event"
          @reidentify="reidentifyTarget = $event"
          @edit="openEdit"
          @changed="reloadCatalog"
        />
      </section>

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

    <SeasonDownloadModal
      v-if="downloadingSeries && series"
      :series-id="series.id"
      :series-title="series.manual_title ?? info?.title"
      :versions="seriesVersions"
      :initial-choices="selectedVersions"
      @close="downloadingSeries = false"
    />

    <DownloadModal v-if="downloadTarget" :collection="downloadTarget" @close="downloadTarget = null" />

    <ProbeModal
      v-if="probeTarget"
      :collection="probeTarget"
      :tmdb-id="catalogItem?.tmdb_id ?? null"
      :tvdb-id="series?.tvdb_id ?? null"
      @close="probeTarget = null"
      @probed="probeTarget = null; reloadCatalog()"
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
      @saved="editTarget = null; reloadCatalog()"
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

    <RelinkModal
      v-if="showingRelinkModal"
      :media-type="mediaType"
      :tmdb-id="tmdbId"
      :title="info?.title ?? null"
      @close="showingRelinkModal = false"
      @relinked="showingRelinkModal = false; afterRelink()"
    />

    <ReidentifyCollectionModal
      v-if="reidentifyTarget"
      :collection="reidentifyTarget"
      @close="reidentifyTarget = null"
      @reidentified="reidentifyTarget = null; reloadCatalog()"
    />
  </div>
</template>

<script setup lang="ts">
import { computed, nextTick, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  CheckCircle, CircleDashed, CircleSlash, Clock, Cloud, DownloadCloud, FolderSync, HardDriveDownload, Image as ImageIcon,
  Layers, Link2, LoaderCircle, MonitorPlay, MonitorX, Search, Send, Trash2
} from 'lucide-vue-next'
import {
  fetchMetadataVocabulary, fetchSeriesCoverage, fetchUploadQueue,
  type MetadataVocabulary, type QueuedUpload, type SeriesCoverage, type TelegramCollection
} from '../api/cinegram'
import {
  checkUploadedFiles, fetchTitle, PAIRED_MATCHES, titlePath, TitleNotFoundError,
  type TitleInfo, type TitleMediaType, type UploadedFileCheck, type UploadedFileQuery
} from '../api/titles'
import { fetchItemDetails } from '../api/jellyfin'
import { collectionsOf } from '../utils/catalog'
import { useCatalogItem } from '../composables/useCatalogItem'
import { useFileSelection } from '../composables/useFileSelection'
import { provideDownloadActivity } from '../composables/useDownloadActivity'
import { useCollectionActions } from '../composables/useCollectionActions'
import { useJellyfinUpload } from '../composables/useJellyfinUpload'
import { useSeriesVersions } from '../composables/useSeriesVersions'
import { useSystemStatus } from '../composables/useSystemStatus'
import { useIsPhone } from '../composables/useIsPhone'
import BackButton from '../components/BackButton.vue'
import TitleHeader from '../components/title/TitleHeader.vue'
import TitleAbout from '../components/title/TitleAbout.vue'
import JellyfinVersionCard from '../components/title/JellyfinVersionCard.vue'
import TelegramVersionCard from '../components/title/TelegramVersionCard.vue'
import SeriesSeasons from '../components/title/SeriesSeasons.vue'
import RelinkModal from '../components/title/RelinkModal.vue'
import type { TitleStatus } from '../components/title/TitleStatus'
import type { MenuItem } from '../components/menu/menuItem'
import SeasonDownloadModal from '../components/item-detail/SeasonDownloadModal.vue'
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
const checkKey = (source: any) => source?.Path || `${fileNameOf(source?.Path)}|${source?.Size ?? ''}`
const checkOf = (source: any) => checks.value.get(checkKey(source))

const jellyfinSources = computed((): any[] => jellyfinItem.value?.MediaSources ?? [])
const movieCollections = computed(() => movie.value?.collections ?? [])

const pairedMovie = computed(() => {
  const byId = new Map(movieCollections.value.map(c => [c.id, c]))
  const paired = new Map<string, TelegramCollection>()
  for (const ms of jellyfinSources.value) {
    const check = checkOf(ms)
    if (check?.collection_id == null || !check.match || !PAIRED_MATCHES.includes(check.match)) continue
    const collection = byId.get(check.collection_id)
    if (!collection) continue
    byId.delete(collection.id)
    paired.set(checkKey(ms), collection)
  }
  return paired
})
const pairedCollectionOf = (source: any) => pairedMovie.value.get(checkKey(source))
const pairedMovieIds = computed(() => new Set([...pairedMovie.value.values()].map(c => c.id)))
const unpairedMovieCollections = computed(() => movieCollections.value.filter(c => !pairedMovieIds.value.has(c.id)))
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
  const sources: { source: any; episode: any | null }[] = props.mediaType === 'movie'
    ? (data.MediaSources ?? []).map((ms: any) => ({ source: ms, episode: null }))
    : (data.seasons ?? []).flatMap((s: any) => (s.episodes ?? []).flatMap((ep: any) =>
      (ep.MediaSources?.length ? ep.MediaSources : [ep]).map((ms: any) => ({ source: ms, episode: ep }))))
  const asked = sources.filter(({ source }) => fileNameOf(source.Path))
  const files: UploadedFileQuery[] = asked.map(({ source, episode }) => ({
    name: fileNameOf(source.Path),
    size: typeof source.Size === 'number' ? source.Size : null,
    path: source.Path ?? null,
    season: episode?.ParentIndexNumber ?? null,
    episode: episode?.IndexNumber ?? null,
  }))
  if (!files.length) return
  try {
    const result = await checkUploadedFiles(props.mediaType, props.tmdbId, files)
    checks.value = new Map(result.map((c, i) => [checkKey(asked[i]!.source), c]))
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

const {
  versions: seriesVersions,
  selected: selectedVersions,
  refresh: refreshVersions,
  select: selectVersion
} = useSeriesVersions(computed(() => (props.mediaType === 'tv' ? series.value?.id ?? null : null)))
const downloadingSeries = ref(false)

const reloadCatalog = async () => {
  await Promise.all([fetchItem(), refreshVersions()])
}

const hasSeasons = computed(() => !!(jellyfinItem.value?.seasons?.length || series.value?.seasons?.length))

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
const showingRelinkModal = ref(false)

const afterRelink = async () => {
  await reloadCatalog()
  if (jellyfinItem.value) await loadChecks(jellyfinItem.value)
}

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
  if (info.value?.jellyfin_id) {
    items.push({ label: 'Relink files on disk', icon: Link2, onSelect: () => { showingRelinkModal.value = true } })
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
  if (titleCollections.value.some(c => c.local_exists)) list.push({ text: 'On disk', tone: 'good', icon: HardDriveDownload })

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
.paired-note {
  margin-bottom: 0.9rem;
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
