<template>
  <section class="glass-panel settings-card stats-card" aria-labelledby="library-stats-heading">
    <h2 id="library-stats-heading">Library</h2>
    <dl class="stats-list">
      <div class="stats-row">
        <dt>Coverage</dt>
        <dd>
          <strong>{{ stats.titlesWithCopy }}</strong> of {{ stats.titlesTotal }} Jellyfin titles have a copy on Telegram
          <span v-if="stats.titlesTotal" class="stats-hint">({{ percent(stats.titlesWithCopy, stats.titlesTotal) }})</span>
        </dd>
      </div>
      <div class="stats-row">
        <dt>Movies</dt>
        <dd>{{ stats.moviesBacked }} of {{ stats.moviesTotal }} backed up</dd>
      </div>
      <div class="stats-row">
        <dt>Series</dt>
        <dd>{{ stats.seriesFull }} complete, {{ stats.seriesPartial }} partial, of {{ stats.seriesTotal }}</dd>
      </div>
      <div class="stats-row">
        <dt>Episodes without a copy</dt>
        <dd v-if="coverage">{{ stats.episodesMissing }} of {{ stats.episodesTotal }}</dd>
        <dd v-else class="stats-hint">{{ coverageError ?? 'Loading…' }}</dd>
      </div>
      <div class="stats-row">
        <dt>On Telegram</dt>
        <dd>
          {{ telegramMovies.length }} movies, {{ telegramSeries.length }} series,
          <strong>{{ formatBytes(stats.telegramBytes) }}</strong>
        </dd>
      </div>
      <div class="stats-row">
        <dt>Last completed upload</dt>
        <dd v-if="lastUpload">
          {{ lastUpload.series_title ?? lastUpload.title }}
          <span class="stats-hint">
            <time :datetime="lastUpload.completed_at ?? undefined">{{ formatAgo(lastUpload.completed_at!) }}</time>
            ({{ formatDate(lastUpload.completed_at) }})
          </span>
        </dd>
        <dd v-else class="stats-hint">{{ uploadsError ?? (uploadsLoaded ? 'None yet' : 'Loading…') }}</dd>
      </div>
    </dl>
  </section>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { fetchSeriesCoverage, fetchUploadHistory, type SeriesCoverage, type UploadTaskRow } from '../../api/cinegram'
import { collectionsOf, hasFiles, seriesBackupState, totalSize } from '../../utils/catalog'
import { formatAgo, formatBytes, formatDate } from '../../utils/format'

/** Backup coverage of the Jellyfin library, size on Telegram and the last finished upload. */
const props = defineProps<{
  jellyfinItems: any[]
  telegramMovies: any[]
  telegramSeries: any[]
}>()

const coverage = ref<Map<string, SeriesCoverage> | null>(null)
const coverageError = ref<string | null>(null)
const uploads = ref<UploadTaskRow[]>([])
const uploadsLoaded = ref(false)
const uploadsError = ref<string | null>(null)

const firstByTmdb = (items: any[]) => {
  const map = new Map<number, any>()
  for (const item of items || []) if (item.tmdb_id != null && !map.has(item.tmdb_id)) map.set(item.tmdb_id, item)
  return map
}

const stats = computed(() => {
  const movies = (props.jellyfinItems || []).filter(i => i.type === 'movie')
  const series = (props.jellyfinItems || []).filter(i => i.type === 'series')
  const telegramMovieByTmdb = firstByTmdb(props.telegramMovies)
  const telegramSeriesByTmdb = firstByTmdb(props.telegramSeries)

  const moviesBacked = movies.filter(m => m.tmdbId != null && hasFiles(telegramMovieByTmdb.get(m.tmdbId)?.collections)).length
  let seriesFull = 0
  let seriesPartial = 0
  for (const s of series) {
    const match = s.tmdbId != null ? telegramSeriesByTmdb.get(s.tmdbId) : undefined
    const state = seriesBackupState(coverage.value?.get(s.id), match)
    if (state === 'backed_up') seriesFull++
    else if (state === 'partial') seriesPartial++
  }

  let episodesTotal = 0
  let episodesMissing = 0
  for (const c of coverage.value?.values() ?? []) {
    episodesTotal += c.episodes_total
    episodesMissing += Math.max(0, c.episodes_total - c.episodes_backed)
  }

  const telegramBytes = [...(props.telegramMovies || []), ...(props.telegramSeries || [])]
    .reduce((sum, item) => sum + totalSize(collectionsOf(item)), 0)

  return {
    moviesTotal: movies.length,
    moviesBacked,
    seriesTotal: series.length,
    seriesFull,
    seriesPartial,
    titlesTotal: movies.length + series.length,
    titlesWithCopy: moviesBacked + seriesFull + seriesPartial,
    episodesTotal,
    episodesMissing,
    telegramBytes,
  }
})

const lastUpload = computed(() => {
  let latest: UploadTaskRow | null = null
  for (const task of uploads.value) {
    if (task.status !== 'completed' || !task.completed_at) continue
    if (!latest || new Date(task.completed_at) > new Date(latest.completed_at!)) latest = task
  }
  return latest
})

const percent = (part: number, whole: number) => `${Math.round((part / whole) * 100)}%`

onMounted(async () => {
  await Promise.all([
    fetchSeriesCoverage()
      .then(list => { coverage.value = new Map(list.map(c => [c.jellyfin_id, c])) })
      .catch((e: any) => { coverageError.value = e.message || 'Episode coverage unavailable' }),
    fetchUploadHistory()
      .then(list => { uploads.value = list })
      .catch((e: any) => { uploadsError.value = e.message || 'Upload history unavailable' })
      .finally(() => { uploadsLoaded.value = true }),
  ])
})
</script>

<style scoped>
.stats-card {
  display: flex;
  flex-direction: column;
  gap: 1rem;
  padding: 1.5rem;
}

.stats-list {
  display: flex;
  flex-direction: column;
  margin: 0;
}

.stats-row {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 0.5rem 0;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
}

.stats-row:last-child {
  border-bottom: none;
}

.stats-row dt {
  font-size: 0.85rem;
  color: var(--text-secondary);
}

.stats-row dd {
  margin: 0;
  overflow-wrap: anywhere;
}

.stats-hint {
  color: var(--on-surface-variant);
  font-size: 0.85rem;
}
</style>
