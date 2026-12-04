<template>
  <div class="media-view">
    <div class="content-header">
      <div class="content-heading">
        <h1>{{ title }}</h1>
        <p class="content-subtitle">{{ subtitle }}</p>
        <p v-if="totalsText" class="content-counts">
          <span>{{ totalsText }}</span>
          <span v-if="isFiltered" class="content-showing">Showing {{ computedItems.length }}</span>
          <span v-if="sortNote">{{ sortNote }}</span>
        </p>
        <p class="sr-only" aria-live="polite">{{ announcement }}</p>
      </div>
      <div v-if="!isPhone" class="filters">
        <CatalogFilters
          :type="props.type"
          v-model:sort-by="sortBy"
          v-model:telegram-filter="telegramFilter"
          v-model:presence-filter="presenceFilter"
          v-model:backup-filter="backupFilter"
        />
        <button class="glass-button" @click="addMediaModalOpen = true" :disabled="loading">
          <Plus :size="16" aria-hidden="true" /> Add Manually
        </button>
        <button class="glass-button primary" @click="emit('refresh')" :disabled="loading">
          <RefreshCw :size="16" :class="{ spinning: loading }" aria-hidden="true" />
          Refresh
        </button>
      </div>
      <div v-else class="filters-compact">
        <button type="button" class="glass-button" :aria-label="activeFilterCount ? `Filters, ${activeFilterCount} active` : 'Filters'" @click="filtersOpen = true">
          <SlidersHorizontal :size="16" aria-hidden="true" /> Filters
          <span v-if="activeFilterCount" class="filter-count" aria-hidden="true">{{ activeFilterCount }}</span>
        </button>
        <button type="button" class="glass-button icon-button" aria-label="Add manually" title="Add manually" @click="addMediaModalOpen = true" :disabled="loading">
          <Plus :size="18" aria-hidden="true" />
        </button>
        <button type="button" class="glass-button primary icon-button" aria-label="Refresh" title="Refresh" @click="emit('refresh')" :disabled="loading">
          <RefreshCw :size="18" :class="{ spinning: loading }" aria-hidden="true" />
        </button>
      </div>
    </div>
    
    <!-- Local Errors (graceful, non-blocking) -->
    <div v-if="activeError" class="local-warning glass-panel">
      <AlertCircle :size="18" />
      <span>{{ activeError }}</span>
    </div>
    <div v-if="props.type === 'series' && coverageError" class="local-warning glass-panel">
      <AlertCircle :size="18" />
      <span>{{ coverageError }}. Series show as backed up when any episode is on Telegram.</span>
    </div>

    <div v-if="loading && computedItems.length === 0" class="state-message">
      <div class="spinner"></div>
      <p>Loading media...</p>
    </div>

    <template v-else-if="computedItems.length === 0">
      <AlsoFoundIn v-if="crossTabGroups.length" :groups="crossTabGroups" :heading="`No matches in ${title}, but found in`" />
      <div v-else class="state-message">
        <p>No media found matching the filters or search query.</p>
      </div>
    </template>

    <template v-else>
      <div class="media-grid">
        <MediaCard
          v-for="item in pagedItems"
          :key="item.id"
          :media="item"
          :telegram-view="props.type === 'telegram'"
          :show-type="props.type === 'telegram' && telegramFilter === 'all'"
          @delete="handleDelete"
          @download-all="handleDownloadAll"
          @download-season="handleDownloadSeason"
          @download-episode="handleDownloadEpisode"
          @upload="handleUpload"
        />
      </div>
      <div ref="sentinel" class="scroll-sentinel">
        <div v-if="hasMore" class="spinner"></div>
      </div>
      <AlsoFoundIn v-if="crossTabGroups.length && !hasMore" :groups="crossTabGroups" heading="Also found in" />
    </template>

    <BaseModal v-if="filtersOpen" title="Filters and sort" sheet @close="filtersOpen = false">
      <CatalogFilters
        :type="props.type"
        stacked
        v-model:sort-by="sortBy"
        v-model:telegram-filter="telegramFilter"
        v-model:presence-filter="presenceFilter"
        v-model:backup-filter="backupFilter"
      />

      <template #footer>
        <button type="button" class="glass-button" :disabled="activeFilterCount === 0" @click="resetFilters">Reset</button>
        <button type="button" class="glass-button primary" @click="filtersOpen = false">Show {{ computedItems.length }} {{ computedItems.length === 1 ? 'title' : 'titles' }}</button>
      </template>
    </BaseModal>

    <!-- TMDB Add Media Modal -->
    <BaseModal v-if="addMediaModalOpen" title="Add Movie or Series Manually" @close="addMediaModalOpen = false">
      <TmdbSearchPanel media-type="multi" initial-query="" select-label="Add" :select-disabled="addingMedia" @select="selectTMDBResult" />

      <template #footer>
        <button @click="addMediaModalOpen = false" class="glass-button">Close</button>
      </template>
    </BaseModal>
  </div>
</template>

<script lang="ts">
const PAGE_SIZE = 48;

import type { BackupFilter, PresenceFilter, SortBy, TelegramFilter } from '../components/catalog/catalogFilters';

interface ViewState {
  sortBy: SortBy;
  telegramFilter: TelegramFilter;
  presenceFilter: PresenceFilter;
  backupFilter: BackupFilter;
  visibleCount: number;
}

// Remembers the filters and how many cards were revealed per library type, so
// returning to a list restores the same view and its saved scroll position.
const viewStateCache = new Map<string, ViewState>();

function getViewState(type: string): ViewState {
  return viewStateCache.get(type) ?? {
    sortBy: 'latest_added',
    telegramFilter: 'all',
    presenceFilter: 'all',
    backupFilter: 'all',
    visibleCount: PAGE_SIZE,
  };
}
</script>

<script setup lang="ts">
import { apiUrl } from '../config';
import { computed, ref, onMounted, onBeforeUnmount, nextTick, watch } from 'vue';
import { RefreshCw, AlertCircle, Plus, SlidersHorizontal } from 'lucide-vue-next';
import CatalogFilters from '../components/catalog/CatalogFilters.vue';
import AlsoFoundIn from '../components/catalog/AlsoFoundIn.vue';
import { useCrossTabMatches } from '../composables/useCrossTabMatches';
import { useIsPhone } from '../composables/useIsPhone';
import MediaCard from '../components/MediaCard.vue';
import BaseModal from '../components/BaseModal.vue';
import TmdbSearchPanel from '../components/tmdb/TmdbSearchPanel.vue';
import type { TmdbSearchResult } from '../composables/useTmdbSearch';
import { normalizeText } from '../utils/normalize';
import { titlePath } from '../api/titles';
import { useNotifications, viewInTransfers } from '../composables/useNotifications';
import { useSystemStatus } from '../composables/useSystemStatus';
import { useConfirm } from '../composables/useConfirm';
import { useCatalogCoverage } from '../composables/useCatalogCoverage';
import type { BackupState, UploadState } from '../components/MediaCard.vue';
import { collectionsOf, hasFiles, latestCopy, seriesBackupState, totalSize } from '../utils/catalog';

const notify = useNotifications();
const ask = useConfirm();
const { refresh: refreshStatus } = useSystemStatus();
const { seriesCoverage, coverageError, uploads, reload: reloadCoverage } = useCatalogCoverage();

const props = defineProps<{
  type: 'movies' | 'series' | 'telegram';
  searchQuery: string;
  jellyfinItems: any[];
  telegramMovies: any[];
  telegramSeries: any[];
  loading: boolean;
  jellyfinError: string | null;
  catalogError: string | null;
}>();

const emit = defineEmits(['refresh']);

const isPhone = useIsPhone();

const { groups: crossTabGroups } = useCrossTabMatches({
  type: () => props.type,
  query: () => props.searchQuery,
  jellyfinItems: () => props.jellyfinItems,
  telegramMovies: () => props.telegramMovies,
  telegramSeries: () => props.telegramSeries,
});
const filtersOpen = ref(false);

const saved = getViewState(props.type);
const sortBy = ref<SortBy>(saved.sortBy);
const telegramFilter = ref<TelegramFilter>(saved.telegramFilter);
const presenceFilter = ref<PresenceFilter>(saved.presenceFilter);
const backupFilter = ref<BackupFilter>(saved.backupFilter);

const title = computed(() => {
  if (props.type === 'telegram') return 'Telegram Library';
  if (props.type === 'movies') return 'Movies';
  return 'Series';
});

const subtitle = computed(() => {
  if (props.type === 'telegram') return 'Cloud backup for your entire media collection';
  if (props.type === 'movies') return 'Manage and sync your cinematic collection';
  return 'Manage and sync your series collection';
});

const activeError = computed(() => {
  if (props.type === 'telegram') {
    return props.catalogError;
  } else {
    return props.jellyfinError;
  }
});

const telegramPathOf = (type: 'movie' | 'series', tmdbId: number) =>
  titlePath(type === 'movie' ? 'movie' : 'tv', tmdbId, 'telegram');

// Upload tasks carry the Jellyfin id of the movie, series, season or episode they upload and, for
// series, the TMDB id of the series, which is how a season or episode task finds its series card.
const uploadStates = computed(() => {
  const byJellyfinId = new Map<string, UploadState>();
  const byTmdb = new Map<string, UploadState>();
  const keep = (map: Map<string, UploadState>, key: string, state: UploadState) => {
    if (map.get(key) !== 'uploading') map.set(key, state);
  };
  for (const task of uploads.value) {
    const state: UploadState | null = task.status === 'uploading' ? 'uploading' : task.status === 'pending' ? 'queued' : null;
    if (!state) continue;
    keep(byJellyfinId, task.jellyfin_id, state);
    if (task.tmdb_id != null) keep(byTmdb, `${task.media_type}:${task.tmdb_id}`, state);
  }
  return { byJellyfinId, byTmdb };
});

// Every title of the current library with its backup state, before search and filters.
const allItems = computed(() => {
  if (props.type === 'telegram') {
    const jellyfinMovies = new Set<number>();
    const jellyfinSeries = new Set<number>();
    for (const ji of props.jellyfinItems || []) {
      if (ji.tmdbId == null) continue;
      (ji.type === 'movie' ? jellyfinMovies : jellyfinSeries).add(ji.tmdbId);
    }
    const ratings = new Map<string, number>();
    for (const ji of props.jellyfinItems || []) {
      if (ji.tmdbId != null) ratings.set(`${ji.type}:${ji.tmdbId}`, ji.rating || 0);
    }

    const movies = (props.telegramMovies || []).map(tm => {
      const collections = collectionsOf(tm);
      return {
        id: `tg-movie-${tm.id}`,
        rawId: tm.id,
        title: tm.title,
        year: tm.release_year,
        type: 'movie' as const,
        synopsis: tm.overview || 'No synopsis available.',
        coverUrl: tm.poster_path ? `https://image.tmdb.org/t/p/w500${tm.poster_path}` : '',
        resolutions: collections.map((c: any) => c.quality).filter(Boolean),
        tags: [],
        tmdbId: tm.tmdb_id,
        isOnTelegram: true,
        isInJellyfin: tm.tmdb_id != null && jellyfinMovies.has(tm.tmdb_id),
        collections: tm.collections,
        collectionCount: collections.length,
        totalSize: totalSize(collections),
        latestCopy: latestCopy(collections),
        dateCreated: tm.created_at || '',
        rating: ratings.get(`movie:${tm.tmdb_id}`) || 0,
      };
    });

    const series = (props.telegramSeries || []).map(ts => {
      const collections = collectionsOf(ts);
      return {
        id: `tg-series-${ts.id}`,
        rawId: ts.id,
        title: ts.manual_title,
        year: ts.release_year,
        type: 'series' as const,
        synopsis: ts.overview || 'TV Show backed up on Telegram.',
        coverUrl: ts.poster_path ? `https://image.tmdb.org/t/p/w500${ts.poster_path}` : '',
        resolutions: [...new Set(collections.map((c: any) => c.quality).filter(Boolean))],
        tags: [],
        tmdbId: ts.tmdb_id,
        isOnTelegram: true,
        isInJellyfin: ts.tmdb_id != null && jellyfinSeries.has(ts.tmdb_id),
        seasons: ts.seasons,
        collectionCount: collections.length,
        totalSize: totalSize(collections),
        latestCopy: latestCopy(collections),
        dateCreated: ts.created_at || '',
        rating: ratings.get(`series:${ts.tmdb_id}`) || 0,
      };
    });

    return [...movies, ...series];
  }

  const telegramMovieByTmdb = new Map<number, any>();
  for (const tm of props.telegramMovies || []) {
    if (tm.tmdb_id != null && !telegramMovieByTmdb.has(tm.tmdb_id)) telegramMovieByTmdb.set(tm.tmdb_id, tm);
  }
  const telegramSeriesByTmdb = new Map<number, any>();
  for (const ts of props.telegramSeries || []) {
    if (ts.tmdb_id != null && !telegramSeriesByTmdb.has(ts.tmdb_id)) telegramSeriesByTmdb.set(ts.tmdb_id, ts);
  }
  const wanted = props.type === 'movies' ? 'movie' : 'series';
  const { byJellyfinId, byTmdb } = uploadStates.value;

  return (props.jellyfinItems || []).filter(item => item.type === wanted).map(item => {
    const upload = byJellyfinId.get(item.id) ?? (item.tmdbId != null ? byTmdb.get(`${item.type}:${item.tmdbId}`) : undefined) ?? null;

    if (item.type === 'movie') {
      const match = item.tmdbId != null ? telegramMovieByTmdb.get(item.tmdbId) : undefined;
      const backed = hasFiles(match?.collections);
      return {
        ...item,
        rawId: match?.id,
        collections: match?.collections,
        isOnTelegram: backed,
        isInJellyfin: true,
        totalSize: match ? totalSize(match.collections || []) : 0,
        backup: (backed ? 'backed_up' : 'none') as BackupState,
        upload,
        telegramPath: backed ? telegramPathOf('movie', item.tmdbId!) : undefined,
      };
    }

    const match = item.tmdbId != null ? telegramSeriesByTmdb.get(item.tmdbId) : undefined;
    const coverage = seriesCoverage.value?.get(item.id);
    const backup: BackupState = seriesBackupState(coverage, match);
    return {
      ...item,
      rawId: match?.id,
      seasons: match?.seasons,
      totalSize: match ? totalSize(collectionsOf(match)) : 0,
      isOnTelegram: backup !== 'none',
      isInJellyfin: true,
      backup,
      episodesBacked: coverage?.episodes_backed,
      episodesTotal: coverage?.episodes_total,
      upload,
      telegramPath: backup !== 'none' && match ? telegramPathOf('series', item.tmdbId!) : undefined,
    };
  });
});

const totalsText = computed(() => {
  const items = allItems.value as any[];
  if (items.length === 0) return '';
  if (props.type === 'telegram') {
    const only = items.filter(i => !i.isInJellyfin).length;
    return `${items.length} ${items.length === 1 ? 'title' : 'titles'}, ${only} only on Telegram`;
  }
  const backed = items.filter(i => i.backup === 'backed_up').length;
  const partial = items.filter(i => i.backup === 'partial').length;
  const none = items.filter(i => i.backup === 'none').length;
  return props.type === 'series'
    ? `${items.length} in Jellyfin, ${backed} backed up, ${partial} partial, ${none} not backed up`
    : `${items.length} in Jellyfin, ${backed} backed up, ${none} not backed up`;
});

const sortNote = computed(() => {
  if (sortBy.value === 'popular' && props.type === 'telegram') return 'Titles not in Jellyfin are listed last';
  if (sortBy.value === 'size' && props.type !== 'telegram') return 'Sorted by size on Telegram, titles without a copy last';
  return '';
});

const activeFilterCount = computed(() => {
  const filters = props.type === 'telegram' ? [telegramFilter.value, presenceFilter.value] : [backupFilter.value];
  return filters.filter(value => value !== 'all').length + (sortBy.value !== 'latest_added' ? 1 : 0);
});

const resetFilters = () => {
  sortBy.value = 'latest_added';
  telegramFilter.value = 'all';
  presenceFilter.value = 'all';
  backupFilter.value = 'all';
};

const isFiltered = computed(() =>
  !!props.searchQuery?.trim() ||
  (props.type === 'telegram' ? telegramFilter.value !== 'all' || presenceFilter.value !== 'all' : backupFilter.value !== 'all'));

const computedItems = computed(() => {
  let list: any[] = [...allItems.value];

  if (props.type === 'telegram') {
    if (telegramFilter.value !== 'all') {
      const wanted = telegramFilter.value === 'movies' ? 'movie' : 'series';
      list = list.filter(item => item.type === wanted);
    }
    if (presenceFilter.value === 'only_telegram') list = list.filter(item => !item.isInJellyfin);
    else if (presenceFilter.value === 'in_jellyfin') list = list.filter(item => item.isInJellyfin);
  }

  // 1. Search Query Filter
  if (props.searchQuery && props.searchQuery.trim() !== '') {
    const q = normalizeText(props.searchQuery);
    list = list.filter(item => item.title && normalizeText(item.title).includes(q));
  }

  // 2. Backup status filter (Jellyfin libraries only)
  if (props.type !== 'telegram') {
    if (backupFilter.value === 'backed_up') list = list.filter(item => item.backup === 'backed_up');
    else if (backupFilter.value === 'partial') list = list.filter(item => item.backup === 'partial');
    else if (backupFilter.value === 'not_backed_up') list = list.filter(item => item.backup === 'none');
  }

  // 3. Sorting
  const timeOf = (value: string | null | undefined) => (value ? new Date(value).getTime() : NaN);
  if (sortBy.value === 'latest_added') {
    const dateOf = props.type === 'telegram'
      ? (item: any) => timeOf(item.latestCopy ?? item.dateCreated)
      : (item: any) => timeOf(item.dateCreated);
    list.sort((a, b) => {
      const timeA = dateOf(a);
      const timeB = dateOf(b);
      const validA = !Number.isNaN(timeA);
      const validB = !Number.isNaN(timeB);
      if (validA && validB) return timeB - timeA;
      if (validA) return -1;
      if (validB) return 1;
      return (b.year || 0) - (a.year || 0);
    });
  } else if (sortBy.value === 'popular') {
    list.sort((a, b) =>
      Number(b.isInJellyfin) - Number(a.isInJellyfin) || (b.rating || 0) - (a.rating || 0));
  } else if (sortBy.value === 'alphabetical') {
    list.sort((a, b) => (a.title || '').localeCompare(b.title || ''));
  } else if (sortBy.value === 'size') {
    list.sort((a, b) => (b.totalSize || 0) - (a.totalSize || 0) || (a.title || '').localeCompare(b.title || ''));
  }

  return list;
});

// Infinite scroll: reveal cards in chunks as a sentinel scrolls into view,
// keeping the DOM small on large libraries.
const visibleCount = ref(saved.visibleCount);
const pagedItems = computed(() => computedItems.value.slice(0, visibleCount.value));
const hasMore = computed(() => visibleCount.value < computedItems.value.length);
const sentinel = ref<HTMLElement | null>(null);
let observer: IntersectionObserver | null = null;

// Persist filters + revealed count so back-navigation restores the exact view.
const persist = () => {
  viewStateCache.set(props.type, {
    sortBy: sortBy.value,
    telegramFilter: telegramFilter.value,
    presenceFilter: presenceFilter.value,
    backupFilter: backupFilter.value,
    visibleCount: visibleCount.value,
  });
};
watch([sortBy, telegramFilter, presenceFilter, backupFilter], persist);

// Announced to screen readers only when a filter or the search changes, after typing settles.
const announcement = ref('');
let announceTimer: ReturnType<typeof setTimeout> | null = null;
watch([telegramFilter, presenceFilter, backupFilter, () => props.searchQuery], () => {
  if (announceTimer) clearTimeout(announceTimer);
  announceTimer = setTimeout(() => {
    const count = computedItems.value.length;
    announcement.value = `Showing ${count} ${count === 1 ? 'title' : 'titles'}`;
  }, 600);
});

const loadMore = () => {
  if (!hasMore.value) return;
  visibleCount.value = Math.min(visibleCount.value + PAGE_SIZE, computedItems.value.length);
  persist();
};

const onIntersect = async (entries: IntersectionObserverEntry[]) => {
  if (!entries[0].isIntersecting || !hasMore.value) return;
  loadMore();
  await nextTick();
  // Keep filling while the sentinel stays on screen (tall viewport / short list).
  if (observer && sentinel.value) {
    observer.unobserve(sentinel.value);
    observer.observe(sentinel.value);
  }
};

onMounted(() => {
  observer = new IntersectionObserver(onIntersect, { rootMargin: '600px' });
  if (sentinel.value) observer.observe(sentinel.value);
});

onBeforeUnmount(() => {
  observer?.disconnect();
  if (announceTimer) clearTimeout(announceTimer);
});

watch(() => props.loading, (loading, wasLoading) => {
  if (wasLoading && !loading) reloadCoverage();
});

// The sentinel only exists once the list has items, which lands after the
// async fetch resolves — later than onMounted. Track the ref so it gets
// observed whenever it appears (and unobserved when it goes away).
watch(sentinel, (el, prev) => {
  if (!observer) return;
  if (prev) observer.unobserve(prev);
  if (el) observer.observe(el);
});

// The movies/series/telegram routes reuse this component, so react to type
// changes by restoring that type's saved view instead of remounting.
watch(() => props.type, (type) => {
  const state = getViewState(type);
  sortBy.value = state.sortBy;
  telegramFilter.value = state.telegramFilter;
  presenceFilter.value = state.presenceFilter;
  backupFilter.value = state.backupFilter;
  visibleCount.value = state.visibleCount;
});

const handleDelete = async (item: any) => {
  if (!(await ask({ title: 'Delete backup', message: `Are you sure you want to delete "${item.title}" from Telegram backups (database records)?`, confirmLabel: 'Delete', danger: true }))) {
    return;
  }
  try {
    const rawId = item.rawId;
    const type = item.type;
    const url = type === 'series' 
      ? `${apiUrl}/series/${rawId}`
      : `${apiUrl}/movies/${rawId}`;
      
    const res = await fetch(url, { method: 'DELETE' });
    if (!res.ok) {
      throw new Error(`Failed to delete: ${res.statusText}`);
    }
    emit('refresh');
  } catch (e: any) {
    console.error(e);
    notify.error(e.message || 'Error deleting backup');
  }
};

const handleDownloadAll = async (media: any) => {
  try {
    let url = '';
    if (media.type === 'series') {
      url = `${apiUrl}/downloads/enqueue/series/${media.rawId}`;
    } else {
      if (!media.collections || media.collections.length === 0) {
        throw new Error('No files found for this movie.');
      }
      url = `${apiUrl}/downloads/enqueue/collection/${media.collections[0].id}`;
    }
    const res = await fetch(url, { method: 'POST' });
    if (!res.ok) throw new Error('Error enqueuing download.');
    notify.success(`Download queued for: ${media.title}`, viewInTransfers);
    refreshStatus();
  } catch (e: any) {
    console.error(e);
    notify.error(e.message || 'Error enqueuing download');
  }
};

const handleDownloadSeason = async (event: { seriesId: number, seasonNumber: number, title: string }) => {
  try {
    const url = `${apiUrl}/downloads/enqueue/series/${event.seriesId}/season/${event.seasonNumber}`;
    const res = await fetch(url, { method: 'POST' });
    if (!res.ok) throw new Error('Error enqueuing download.');
    notify.success(`Download queued for Season ${event.seasonNumber} of ${event.title}`, viewInTransfers);
    refreshStatus();
  } catch (e: any) {
    console.error(e);
    notify.error(e.message || 'Error enqueuing download');
  }
};

const handleDownloadEpisode = async (event: { seriesId: number, seasonNumber: number, episodeNumber: number, title: string }) => {
  try {
    const url = `${apiUrl}/downloads/enqueue/series/${event.seriesId}/season/${event.seasonNumber}/episode/${event.episodeNumber}`;
    const res = await fetch(url, { method: 'POST' });
    if (!res.ok) throw new Error('Error enqueuing download.');
    notify.success(`Download queued for S${event.seasonNumber.toString().padStart(2, '0')}E${event.episodeNumber.toString().padStart(2, '0')} of ${event.title}`, viewInTransfers);
    refreshStatus();
  } catch (e: any) {
    console.error(e);
    notify.error(e.message || 'Error enqueuing download');
  }
};

const handleUpload = async (media: any) => {
  if (!media.path) {
    notify.error('Could not find the local file path in Jellyfin.');
    return;
  }
  try {
    const url = `${apiUrl}/uploads/enqueue`;
    const payload = {
      jellyfin_id: media.id,
      tmdb_id: media.tmdbId,
      media_type: media.type,
      path: media.path,
      title: media.title,
      year: media.year
    };
    const res = await fetch(url, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload)
    });
    if (!res.ok) throw new Error('Error queuing the upload.');
    notify.success(`Upload queued for: ${media.title}`, viewInTransfers);
    refreshStatus();
    reloadCoverage();
  } catch (e: any) {
    console.error(e);
    notify.error(e.message || 'Error enqueuing upload');
  }
};

const addMediaModalOpen = ref(false);
const addingMedia = ref(false);

const selectTMDBResult = async (result: TmdbSearchResult) => {
  addingMedia.value = true;
  try {
    const res = await fetch(`${apiUrl}/maintenance/create-media`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        tmdb_id: result.id,
        media_type: result.media_type
      })
    });
    if (res.ok) {
      notify.success(`"${result.title}" (${result.year}) added successfully to the local library.`);
      addMediaModalOpen.value = false;
      emit('refresh'); // trigger library refresh
    } else {
      const txt = await res.text();
      notify.error("Error adding: " + txt);
    }
  } catch (err) {
    console.error(err);
    notify.error("Connection error.");
  } finally {
    addingMedia.value = false;
  }
};
</script>

<style scoped>
.content-heading h1 {
  font-size: 2rem;
  font-weight: 700;
  letter-spacing: -0.01em;
}

.content-counts {
  display: flex;
  flex-wrap: wrap;
  gap: 4px 12px;
  margin-top: 6px;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

.content-showing {
  color: var(--secondary);
  font-weight: 600;
}

.content-heading {
  flex: 1 1 380px;
  min-width: min(380px, 100%);
}

.filters {
  flex: 0 1 auto;
  flex-wrap: wrap;
  justify-content: flex-end;
}

.filters .glass-button {
  white-space: nowrap;
}

.filters-compact {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
}

.filters-compact .glass-button {
  min-height: 44px;
  justify-content: center;
}

.filters-compact .icon-button {
  width: 44px;
  padding: 0;
}

.filters-compact .glass-button:first-child {
  margin-right: auto;
}

.filter-count {
  min-width: 20px;
  height: 20px;
  padding: 0 6px;
  border-radius: var(--r-full);
  background: var(--primary);
  color: var(--on-primary);
  font-size: 0.75rem;
  line-height: 20px;
  text-align: center;
}

@media (max-width: 768px) {
  .content-heading {
    flex: none;
  }
}

.scroll-sentinel {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 100%;
  min-height: 1px;
  padding: var(--sp-md) 0;
}
</style>
