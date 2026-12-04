<template>
  <div class="downloads-view">
    <div class="content-header">
      <div class="content-heading">
        <h1>Downloads</h1>
        <p class="content-subtitle">Files detected in the downloads folder, guessed against TMDB</p>
      </div>
      <div class="content-header-actions">
        <button
          v-if="view === 'pending'"
          class="glass-button"
          :disabled="isReidentifying"
          title="Re-run TMDB identification for every pending file"
          @click="reidentifyAll"
        >
          <Sparkles :size="16" :class="{ spinning: isReidentifying }" />
          Retry identification
        </button>
        <button
          class="glass-button"
          :disabled="isRescanning"
          title="Look for files the folder watcher missed"
          @click="rescanFolder"
        >
          <FolderSearch :size="16" :class="{ spinning: isRescanning }" />
          Scan folder
        </button>
        <button class="glass-button primary" @click="fetchFiles">
          <RefreshCw :size="16" :class="{ spinning: isLoading }" />
          Refresh
        </button>
      </div>
    </div>

    <div class="tabs">
      <button type="button" class="glass-button" :class="{ active: view === 'pending' }" :aria-pressed="view === 'pending'" @click="view = 'pending'">
        Pending
        <span v-if="pendingRows.length" class="tab-count">{{ pendingRows.length }}</span>
      </button>
      <button type="button" class="glass-button" :class="{ active: view === 'history' }" :aria-pressed="view === 'history'" @click="view = 'history'">
        History
      </button>
    </div>

    <div v-if="view === 'pending' && pendingRows.length > 0" class="glass-panel batch-bar">
      <div class="batch-bar-selection">
        <button class="glass-button" @click="selectAllPending">Select all pending</button>
        <button class="glass-button" :disabled="selectedIds.size === 0" @click="clearSelection">Clear selection</button>
        <span class="selection-count">{{ selectedIds.size }} selected</span>
      </div>
      <div class="batch-bar-actions">
        <button
          class="glass-button success"
          :disabled="selectedIds.size === 0 || isBatchActing"
          @click="confirmSelected"
        >
          <Check :size="16" />
          Confirm selected
        </button>
        <button
          class="glass-button"
          :disabled="selectedIds.size === 0 || isBatchActing"
          @click="openBatchCorrect"
        >
          <Edit3 :size="16" />
          Correct selected
        </button>
      </div>
    </div>

    <div v-if="view === 'history' && historyRows.length > 0" class="glass-panel history-filters">
      <div class="history-search">
        <Search :size="16" class="history-search-icon" aria-hidden="true" />
        <input v-model="historyQuery" type="search" placeholder="File name or title" aria-label="Search the history by file name or title" />
      </div>
      <div class="segmented" role="group" aria-label="Status">
        <button
          v-for="option in statusOptions"
          :key="option.value"
          type="button"
          :class="{ active: statusFilter === option.value }"
          :aria-pressed="statusFilter === option.value"
          @click="statusFilter = option.value"
        >
          {{ option.label }} <span class="segment-count">{{ option.count }}</span>
        </button>
      </div>
    </div>

    <p v-if="view === 'history' && historyRows.length > 0" class="history-count" aria-live="polite">
      {{ filteredHistory.length === historyRows.length ? `${historyRows.length} files` : `${filteredHistory.length} of ${historyRows.length} files` }}
    </p>

    <div v-if="isLoading && files.length === 0" class="empty-state">Loading&hellip;</div>
    <div v-else-if="visibleRows.length === 0" class="empty-state">
      {{ emptyText }}
    </div>
    <div v-else class="task-list">
      <WatchedFileCard
        v-for="row in visibleRows"
        :key="row.id"
        :row="row"
        :pending="view === 'pending'"
        :selected="selectedIds.has(row.id)"
        :busy="isBatchActing"
        :library-link="linkOf(row)"
        @toggle-select="toggleSelect(row.id)"
        @confirm="confirmRow(row)"
        @correct="openSingleCorrect(row)"
      />
      <button
        v-if="view === 'history' && hiddenCount > 0"
        type="button"
        class="glass-button show-more"
        @click="historyLimit += HISTORY_PAGE"
      >
        Show {{ Math.min(HISTORY_PAGE, hiddenCount) }} more ({{ hiddenCount }} left)
      </button>
    </div>

    <CorrectIdentityModal
      v-if="correcting"
      :target-row="correctTarget"
      :selected-count="selectedIds.size"
      @close="correcting = false"
      @corrected="onCorrected"
      @batch-select="applyBatchCorrection"
    />
  </div>
</template>

<script setup lang="ts">
import { ref, computed, watch } from 'vue';
import { RefreshCw, Check, Edit3, Sparkles, FolderSearch, Search } from 'lucide-vue-next';
import { confirmWatchedFile, correctWatchedFile, type WatchedFile, type WatchedFileResolution } from '../api/cinegram';
import { useWatchedFiles, guessLabel, libraryLinker } from '../composables/useWatchedFiles';
import { normalizeText } from '../utils/normalize';
import type { TmdbSearchResult } from '../composables/useTmdbSearch';
import WatchedFileCard from '../components/downloads/WatchedFileCard.vue';
import CorrectIdentityModal from '../components/downloads/CorrectIdentityModal.vue';
import { useNotifications } from '../composables/useNotifications';
import { useConfirm } from '../composables/useConfirm';
import { useSystemStatus } from '../composables/useSystemStatus';

const notify = useNotifications();
const ask = useConfirm();
const { refresh: refreshStatus } = useSystemStatus();

const {
  files,
  isLoading,
  isReidentifying,
  isRescanning,
  pendingRows,
  historyRows,
  fetchFiles,
  reidentifyAll,
  rescanFolder
} = useWatchedFiles();

const props = defineProps<{
  jellyfinItems?: any[];
  telegramMovies?: any[];
  telegramSeries?: any[];
}>();

const view = ref<'pending' | 'history'>('pending');
const selectedIds = ref<Set<number>>(new Set());
const isBatchActing = ref(false);

const linkOf = computed(() => libraryLinker(props.jellyfinItems, props.telegramMovies, props.telegramSeries));

const HISTORY_PAGE = 50;
const STATUS_ORDER = ['moved', 'removed', 'error'];
const historyQuery = ref('');
const statusFilter = ref('all');
const historyLimit = ref(HISTORY_PAGE);

const statusOptions = computed(() => {
  const counts = new Map<string, number>();
  for (const row of historyRows.value) counts.set(row.status, (counts.get(row.status) ?? 0) + 1);
  if (statusFilter.value !== 'all' && !counts.has(statusFilter.value)) counts.set(statusFilter.value, 0);
  const rank = (status: string) => (STATUS_ORDER.indexOf(status) + 1) || STATUS_ORDER.length + 1;
  const statuses = [...counts.keys()].sort((a, b) => rank(a) - rank(b) || a.localeCompare(b));
  return [
    { value: 'all', label: 'All', count: historyRows.value.length },
    ...statuses.map(status => ({ value: status, label: status.charAt(0).toUpperCase() + status.slice(1), count: counts.get(status) ?? 0 })),
  ];
});

const filteredHistory = computed(() => {
  const query = normalizeText(historyQuery.value);
  return historyRows.value
    .filter(row => statusFilter.value === 'all' || row.status === statusFilter.value)
    .filter(row => !query || normalizeText(row.filename).includes(query) || normalizeText(row.guess_title).includes(query))
    .sort((a, b) => new Date(b.first_seen_at).getTime() - new Date(a.first_seen_at).getTime());
});

const hiddenCount = computed(() => Math.max(0, filteredHistory.value.length - historyLimit.value));

watch([historyQuery, statusFilter], () => { historyLimit.value = HISTORY_PAGE; });

const visibleRows = computed(() =>
  view.value === 'pending' ? pendingRows.value : filteredHistory.value.slice(0, historyLimit.value));

const emptyText = computed(() => {
  if (view.value === 'pending') return 'Nothing pending. The downloads folder is all caught up.';
  return historyRows.value.length ? 'No files match the search or status.' : 'No history yet.';
});

const notifyResolved = (resolution: WatchedFileResolution, verb: string) => {
  const to = linkOf.value({ guess_tmdb_id: resolution.tmdb_id, guess_media_type: resolution.media_type });
  notify.success(
    `${verb} "${resolution.filename}" as ${resolution.title}. It moves into the library shortly.`,
    to ? { action: { label: `Open ${resolution.title}`, to } } : undefined,
  );
};

const toggleSelect = (id: number) => {
  if (selectedIds.value.has(id)) {
    selectedIds.value.delete(id);
  } else {
    selectedIds.value.add(id);
  }
  selectedIds.value = new Set(selectedIds.value);
};

const selectAllPending = () => {
  const pending = files.value.filter(f => f.status === 'pending' || f.status === 'notified');
  selectedIds.value = new Set(pending.map(f => f.id));
};

const clearSelection = () => {
  selectedIds.value = new Set();
};

const confirmRow = async (row: WatchedFile) => {
  if (!row.guess_tmdb_id) return;
  if (!(await ask({ title: 'Move into the library', message: `Move "${row.filename}" into the library as "${guessLabel(row)}"?`, confirmLabel: 'Move' }))) return;
  try {
    const resolution = await confirmWatchedFile(row.id, row.guess_tmdb_id, row.guess_season, row.guess_episode, row.guess_media_type);
    notifyResolved(resolution, 'Confirmed');
    await fetchFiles();
    refreshStatus();
  } catch (err) {
    console.error(err);
    notify.error(`Failed to confirm ${row.filename}.`);
  }
};

const confirmSelected = async () => {
  const count = selectedIds.value.size;
  if (!(await ask({ title: 'Move into the library', message: `Move ${count} selected file(s) into the library?`, confirmLabel: 'Move' }))) return;

  isBatchActing.value = true;
  const targets = files.value.filter(f => selectedIds.value.has(f.id));
  const skipped: string[] = [];
  const failed: string[] = [];

  try {
    for (const row of targets) {
      if (!row.guess_tmdb_id) {
        skipped.push(row.filename);
        continue;
      }
      try {
        await confirmWatchedFile(row.id, row.guess_tmdb_id, row.guess_season, row.guess_episode, row.guess_media_type);
      } catch (err) {
        console.error(err);
        failed.push(row.filename);
      }
    }
  } finally {
    isBatchActing.value = false;
    clearSelection();
    await fetchFiles();
    refreshStatus();
  }

  const confirmed = targets.length - skipped.length - failed.length;
  if (confirmed > 0) notify.success(`Confirmed ${confirmed} ${confirmed === 1 ? 'file' : 'files'}. They move into the library shortly.`);
  if (skipped.length || failed.length) {
    const parts: string[] = [];
    if (skipped.length) parts.push(`No TMDB guess, skipped: ${skipped.join(', ')}`);
    if (failed.length) parts.push(`Failed to confirm: ${failed.join(', ')}`);
    notify.error(parts.join('\n'));
  }
};

const onCorrected = (resolution: WatchedFileResolution) => {
  correcting.value = false;
  notifyResolved(resolution, 'Corrected');
  fetchFiles();
  refreshStatus();
};

const correcting = ref(false);
const correctTarget = ref<WatchedFile | null>(null);

const openSingleCorrect = (row: WatchedFile) => {
  correctTarget.value = row;
  correcting.value = true;
};

const openBatchCorrect = () => {
  correctTarget.value = null;
  correcting.value = true;
};

const applyBatchCorrection = async (result: TmdbSearchResult) => {
  isBatchActing.value = true;
  correcting.value = false;
  const targets = files.value.filter(f => selectedIds.value.has(f.id));
  const failed: string[] = [];

  try {
    for (const row of targets) {
      try {
        await correctWatchedFile(row.id, result.id, row.guess_season, row.guess_episode, result.media_type);
      } catch (err) {
        console.error(err);
        failed.push(row.filename);
      }
    }
  } finally {
    isBatchActing.value = false;
    clearSelection();
    await fetchFiles();
    refreshStatus();
  }

  if (failed.length) {
    notify.error(`Failed to correct: ${failed.join(', ')}`);
  }
};
</script>

<style scoped src="../components/downloads/buttons.css"></style>
<style scoped>
.downloads-view {
  display: flex;
  flex-direction: column;
}

.content-header-actions {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
}

.tabs {
  display: flex;
  gap: 8px;
  margin-bottom: var(--sp-sm);
}

.tab-count {
  margin-left: 6px;
  opacity: 0.7;
  font-size: 0.8em;
}

.batch-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px;
  padding: 14px 18px;
  margin-bottom: var(--sp-md);
}

.batch-bar-selection,
.batch-bar-actions {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
}

.selection-count {
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

.task-list {
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding-bottom: 24px;
}

.history-filters {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 12px;
  padding: 12px 16px;
  margin-bottom: var(--sp-sm);
}

.history-search {
  position: relative;
  flex: 1 1 240px;
  min-width: 0;
}

.history-search-icon {
  position: absolute;
  left: 12px;
  top: 50%;
  transform: translateY(-50%);
  color: var(--on-surface-variant);
}

.history-search input {
  width: 100%;
  min-height: 40px;
  padding: 8px 12px 8px 36px;
  border: 1px solid var(--glass-border);
  border-radius: var(--r-lg);
  background: var(--surface-container-low);
  color: var(--on-surface);
  font: inherit;
}

.segmented {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  padding: 4px;
  background: var(--surface-container-low);
  border: 1px solid var(--glass-border);
  border-radius: var(--r-xl);
}

.segmented button {
  min-height: 36px;
  padding: 6px 12px;
  border: none;
  border-radius: var(--r-lg);
  background: transparent;
  color: var(--on-surface-variant);
  font: inherit;
  font-size: 0.85rem;
  font-weight: 600;
  cursor: pointer;
}

.segmented button:hover {
  color: var(--on-surface);
}

.segmented button.active {
  background: var(--primary);
  color: var(--on-primary);
}

.segment-count {
  margin-left: 4px;
  font-weight: 400;
  opacity: 0.85;
}

.history-count {
  margin: 0 0 var(--sp-sm);
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

.show-more {
  align-self: center;
}

@media (max-width: 768px) {
  .segmented button {
    min-height: 44px;
  }
}

.empty-state {
  padding: 32px;
  text-align: center;
  color: var(--text-secondary);
  background: rgba(0, 0, 0, 0.2);
  border-radius: 12px;
  border: 1px dashed var(--glass-border);
}

.spinning {
  animation: spin 1s linear infinite;
}
</style>
