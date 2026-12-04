<template>
  <div class="queue-view">
    <div class="content-header">
      <div class="content-heading">
        <h1>Transfers</h1>
        <p class="content-subtitle">Media flow between the Jellyfin server and Telegram cloud storage</p>
      </div>
      <button class="glass-button primary" @click="refreshAll">
        <RefreshCw :size="16" :class="{ spinning: isLoading }" />
        Refresh
      </button>
    </div>

    <div v-if="queuesStopped" class="queue-banner" :class="`tone-${queueHealth.tone}`">
      <TriangleAlert :size="18" aria-hidden="true" />
      <span>{{ queuesStopped }}</span>
      <router-link :to="{ path: '/system', hash: '#health' }" class="queue-banner-link">See system health</router-link>
    </div>

    <div class="stats-bento">
      <div class="stat-card glass-panel">
        <span class="stat-label label-caps">Running</span>
        <span class="stat-value" style="color: var(--primary);">{{ counts.running }}</span>
        <span class="stat-split">{{ split('running') }}</span>
      </div>
      <div class="stat-card glass-panel">
        <span class="stat-label label-caps">Queued</span>
        <span class="stat-value" style="color: var(--secondary);">{{ counts.queued }}</span>
        <span class="stat-split">{{ split('queued') }}</span>
      </div>
      <div class="stat-card glass-panel">
        <span class="stat-label label-caps">Failed</span>
        <span class="stat-value" style="color: var(--error);">{{ counts.failed }}</span>
        <span class="stat-split">{{ split('failed') }}</span>
      </div>
      <div class="stat-card glass-panel">
        <span class="stat-label label-caps">Queue Health</span>
        <span class="stat-status">
          <span class="status-dot" :class="`tone-${queueHealth.tone}`" aria-hidden="true"></span>
          {{ queueHealth.label }}
        </span>
        <span class="stat-split">{{ queueHealth.detail }}</span>
      </div>
    </div>

    <div class="tabs">
      <button type="button" class="glass-button" :class="{ active: tab === 'queue' }" :aria-pressed="tab === 'queue'" @click="setTab('queue')">
        Queue
        <span v-if="queueItemCount" class="tab-count">{{ queueItemCount }}</span>
      </button>
      <button type="button" class="glass-button" :class="{ active: tab === 'history' }" :aria-pressed="tab === 'history'" @click="setTab('history')">
        History
        <span v-if="historyLoaded" class="tab-count">{{ historyItems.length }}</span>
      </button>
    </div>

    <div v-if="tab === 'queue'" class="queue-container">
      <section v-for="section in sections" :key="section.direction" class="queue-section" :aria-labelledby="`queue-${section.direction}`">
        <h2 :id="`queue-${section.direction}`">{{ section.heading }}</h2>
        <p v-if="section.entries.length === 0" class="empty-state">{{ section.empty }}</p>
        <div v-else class="task-list">
          <template v-for="entry in section.entries" :key="entry.key">
            <TaskGroup
              v-if="entry.items.length > 1"
              :items="entry.items"
              :queue-length="section.queueLength"
              :now="now"
              :initially-expanded="entry.items.length <= GROUP_EXPANDED_UP_TO"
              @cancel="cancelOne"
              @retry="retryOne"
              @cancel-queued="cancelQueued"
              @retry-failed="retryFailed"
            />
            <TaskCard
              v-else
              :item="entry.items[0]"
              :queue-length="section.queueLength"
              :now="now"
              @cancel="cancelOne"
              @retry="retryOne"
            />
          </template>
        </div>
      </section>
    </div>

    <div v-else class="history-tab">
      <h2 class="sr-only">History</h2>
      <div class="history-toolbar">
        <p class="history-note">Completed and failed transfers of both directions. Cancelled tasks are deleted, so they do not appear here.</p>
        <button type="button" class="glass-button" :disabled="completedCount === 0 || clearing" @click="clearCompleted">
          <Trash2 :size="16" aria-hidden="true" />
          Clear completed
          <span v-if="completedCount" class="tab-count">{{ completedCount }}</span>
        </button>
      </div>
      <p v-if="historyError" class="error-msg" role="alert">{{ historyError }}</p>
      <p v-else-if="!historyLoaded" class="empty-state">Loading history…</p>
      <HistoryList v-else :items="historyItems" :now="now" />
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { RefreshCw, TriangleAlert, Trash2 } from 'lucide-vue-next';
import TaskCard from '../components/transfers/TaskCard.vue';
import TaskGroup from '../components/transfers/TaskGroup.vue';
import HistoryList from '../components/transfers/HistoryList.vue';
import { useConfirm } from '../composables/useConfirm';
import { useNotifications } from '../composables/useNotifications';
import { useSystemStatus } from '../composables/useSystemStatus';
import { usePolling } from '../composables/usePolling';
import { QUEUE_POLL_MS } from '../composables/useDownloadActivity';
import {
  cancelTransfer, clearCompletedTasks, fetchDownloadHistory, fetchDownloadQueue, fetchUploadHistory, fetchUploadQueue,
  retryTransfer,
} from '../api/cinegram';
import type { DownloadTaskRow, LoopState, TransferDirection, UploadTaskRow } from '../api/cinegram';
import {
  ACTIVE_STATUSES, FINISHED_STATUSES, directionWords, groupKeyOf, groupTitleOf, serverDate, titleOf,
} from '../utils/transfers';
import type { TransferItem } from '../utils/transfers';

const GROUP_EXPANDED_UP_TO = 6;

const route = useRoute();
const router = useRouter();
const uploads = ref<UploadTaskRow[]>([]);
const downloads = ref<DownloadTaskRow[]>([]);
const historyDownloads = ref<DownloadTaskRow[]>([]);
const historyUploads = ref<UploadTaskRow[]>([]);
const historyLoaded = ref(false);
const historyError = ref<string | null>(null);
const isLoading = ref(false);
const clearing = ref(false);
const now = ref(Date.now());
const ask = useConfirm();
const notify = useNotifications();
const { health, healthError, queuesStopped, refresh: refreshStatus } = useSystemStatus();

type Tab = 'queue' | 'history';
const tab = ref<Tab>(route.query.tab === 'history' ? 'history' : 'queue');
const setTab = (next: Tab) => {
  tab.value = next;
  router.replace({ query: { ...route.query, tab: next === 'history' ? 'history' : undefined } });
};
watch(() => route.query.tab, value => { tab.value = value === 'history' ? 'history' : 'queue'; });

type Bucket = 'running' | 'queued' | 'failed';
const bucketOf = (status: string): Bucket | null =>
  status === 'pending' ? 'queued'
    : status === 'downloading' || status === 'uploading' ? 'running'
    : status === 'failed' ? 'failed'
    : null;
const countBy = (tasks: { status: string }[], bucket: Bucket) => tasks.filter(t => bucketOf(t.status) === bucket).length;

const counts = computed(() => ({
  running: countBy(downloads.value, 'running') + countBy(uploads.value, 'running'),
  queued: countBy(downloads.value, 'queued') + countBy(uploads.value, 'queued'),
  failed: countBy(downloads.value, 'failed') + countBy(uploads.value, 'failed'),
}));
const split = (bucket: Bucket) => `${countBy(downloads.value, bucket)} down, ${countBy(uploads.value, bucket)} up`;
const queueItemCount = computed(() => downloads.value.length + uploads.value.length);

const loopWords: Record<LoopState, string> = {
  waiting: 'waiting',
  running: 'running',
  done: 'done',
  skipped: 'not started',
  stopped: 'stopped',
  crashed: 'crashed',
};

const queueHealth = computed<{ tone: 'good' | 'warn' | 'bad' | 'muted'; label: string; detail: string }>(() => {
  if (healthError.value) return { tone: 'bad', label: 'Unknown', detail: healthError.value };
  const report = health.value;
  if (!report) return { tone: 'muted', label: 'Checking…', detail: '' };
  if (report.bot.state === 'disabled') return { tone: 'warn', label: 'Stopped', detail: 'The bot is disabled' };
  if (report.bot.state === 'failed') return { tone: 'bad', label: 'Stopped', detail: 'The bot failed to start' };
  const loops = ['Downloader', 'Uploader'].map(name => report.loops.find(l => l.name === name));
  const [down, up] = loops;
  const detail = `Downloads ${down ? loopWords[down.state] : 'missing'}, uploads ${up ? loopWords[up.state] : 'missing'}`;
  if (loops.some(l => !l || l.state === 'crashed' || l.state === 'stopped')) return { tone: 'bad', label: 'Stopped', detail };
  if (loops.every(l => l!.state === 'running')) return { tone: 'good', label: 'Running', detail };
  return { tone: 'warn', label: 'Waiting', detail };
});

const asItems = (direction: TransferDirection, rows: (DownloadTaskRow | UploadTaskRow)[]) =>
  rows.map(row => ({ direction, row }) as TransferItem);

/** Consecutive or not, tasks sharing a group key are listed together where the first of them stands. */
const groupEntries = (items: TransferItem[]) => {
  const groups = new Map<string, TransferItem[]>();
  for (const item of items) {
    const key = groupKeyOf(item);
    const group = groups.get(key);
    if (group) group.push(item);
    else groups.set(key, [item]);
  }
  return [...groups].map(([key, groupItems]) => ({ key, items: groupItems }));
};

const sections = computed(() => [
  {
    direction: 'upload' as const,
    heading: 'Uploads (To Telegram)',
    empty: 'No active uploads.',
    queueLength: uploads.value.filter(t => ACTIVE_STATUSES.includes(t.status)).length,
    entries: groupEntries(asItems('upload', uploads.value)),
  },
  {
    direction: 'download' as const,
    heading: 'Downloads (To Local Storage)',
    empty: 'No active downloads.',
    queueLength: downloads.value.filter(t => ACTIVE_STATUSES.includes(t.status)).length,
    entries: groupEntries(asItems('download', downloads.value)),
  },
]);

const finishedAt = (item: TransferItem) => serverDate(item.row.completed_at ?? item.row.created_at).getTime();
const historyItems = computed(() =>
  [...asItems('download', historyDownloads.value), ...asItems('upload', historyUploads.value)]
    .filter(item => FINISHED_STATUSES.includes(item.row.status))
    .sort((a, b) => finishedAt(b) - finishedAt(a)));
const completedDownloads = computed(() => historyDownloads.value.filter(t => t.status === 'completed').length);
const completedUploads = computed(() => historyUploads.value.filter(t => t.status === 'completed').length);
const completedCount = computed(() => completedDownloads.value + completedUploads.value);

const fetchQueues = async () => {
  isLoading.value = true;
  try {
    const [up, down] = await Promise.all([fetchUploadQueue(), fetchDownloadQueue()]);
    uploads.value = up;
    downloads.value = down;
  } catch (error) {
    console.error('Error fetching queues:', error);
  } finally {
    now.value = Date.now();
    isLoading.value = false;
  }
};

const fetchHistory = async () => {
  try {
    const [down, up] = await Promise.all([fetchDownloadHistory(), fetchUploadHistory()]);
    historyDownloads.value = down;
    historyUploads.value = up;
    historyError.value = null;
    historyLoaded.value = true;
  } catch (error) {
    historyError.value = error instanceof Error ? error.message : 'History unavailable';
  }
};

const refreshAll = () => {
  fetchQueues();
  if (tab.value === 'history') fetchHistory();
};

const afterChange = () => {
  fetchQueues();
  refreshStatus();
  if (historyLoaded.value) fetchHistory();
};

const plural = (count: number, direction: TransferDirection) =>
  `${count} ${count === 1 ? directionWords[direction].noun : directionWords[direction].plural}`;

const cancelOne = async (item: TransferItem) => {
  const running = item.row.status === 'downloading' || item.row.status === 'uploading';
  const message = item.direction === 'upload'
    ? 'Cancel this upload? Files it already finished stay in the library; the one in progress is removed.'
    : running ? `Cancel the download of ${titleOf(item)}? The part already downloaded is discarded.` : `Remove ${titleOf(item)} from the download queue?`;
  const label = `Cancel ${directionWords[item.direction].noun}`;
  if (!(await ask({ title: label, message, confirmLabel: label, cancelLabel: 'Keep', danger: true }))) return;
  try {
    await cancelTransfer(item.direction, item.row.id);
  } catch (err) {
    console.error(err);
    notify.error(`Could not cancel the ${directionWords[item.direction].noun}.`);
  }
  afterChange();
};

const retryOne = async (item: TransferItem) => {
  try {
    await retryTransfer(item.direction, item.row.id);
  } catch (err) {
    console.error(err);
    notify.error(`Could not retry the ${directionWords[item.direction].noun}.`);
  }
  afterChange();
};

/** Runs `action` on every task, one after another, and reports how many went through. */
const runAll = async (items: TransferItem[], action: (item: TransferItem) => Promise<void>) => {
  let done = 0;
  for (const item of items) {
    try {
      await action(item);
      done++;
    } catch (err) {
      console.error(err);
    }
  }
  return done;
};

const cancelQueued = async (items: TransferItem[]) => {
  const direction = items[0].direction;
  const group = groupTitleOf(items[0]);
  if (!(await ask({
    title: 'Cancel all queued',
    message: `Remove ${plural(items.length, direction)} of ${group} from the queue? Running and failed ones stay.`,
    confirmLabel: `Cancel ${plural(items.length, direction)}`,
    cancelLabel: 'Keep',
    danger: true,
  }))) return;
  const done = await runAll(items, item => cancelTransfer(item.direction, item.row.id));
  if (done === items.length) notify.success(`Cancelled ${plural(done, direction)} of ${group}.`);
  else notify.error(`Cancelled ${done} of ${plural(items.length, direction)} of ${group}; the rest failed.`);
  afterChange();
};

const retryFailed = async (items: TransferItem[]) => {
  const direction = items[0].direction;
  const group = groupTitleOf(items[0]);
  if (!(await ask({
    title: 'Retry all failed',
    message: `Queue ${plural(items.length, direction)} of ${group} again?`,
    confirmLabel: `Retry ${plural(items.length, direction)}`,
  }))) return;
  const done = await runAll(items, item => retryTransfer(item.direction, item.row.id));
  if (done === items.length) notify.success(`Queued ${plural(done, direction)} of ${group} again.`);
  else notify.error(`Retried ${done} of ${plural(items.length, direction)} of ${group}; the rest failed.`);
  afterChange();
};

const clearCompleted = async () => {
  const parts = [
    completedDownloads.value ? `${completedDownloads.value} completed ${completedDownloads.value === 1 ? 'download' : 'downloads'}` : null,
    completedUploads.value ? `${completedUploads.value} completed ${completedUploads.value === 1 ? 'upload' : 'uploads'}` : null,
  ].filter(Boolean).join(' and ');
  if (!(await ask({
    title: 'Clear completed',
    message: `Remove ${parts} from the history? Failed tasks stay, and no file is deleted from disk or Telegram.`,
    confirmLabel: `Clear ${completedCount.value}`,
    cancelLabel: 'Keep',
    danger: true,
  }))) return;
  clearing.value = true;
  try {
    const cleared = await clearCompletedTasks();
    notify.success(`Cleared ${plural(cleared.cleared_downloads, 'download')} and ${plural(cleared.cleared_uploads, 'upload')} from the history.`);
    await fetchHistory();
  } catch (err) {
    console.error(err);
    notify.error('Could not clear the completed tasks.');
  } finally {
    clearing.value = false;
  }
};

watch(tab, value => { if (value === 'history' && !historyLoaded.value) fetchHistory(); }, { immediate: true });
usePolling(fetchQueues, QUEUE_POLL_MS);
</script>

<style scoped>
.queue-view {
  display: flex;
  flex-direction: column;
}

.stats-bento {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: var(--gutter);
  margin-bottom: var(--sp-lg);
}

.stat-card {
  padding: var(--sp-md);
  border-radius: var(--r-xl);
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.stat-label {
  color: var(--on-surface-variant);
  opacity: 0.7;
}

.stat-value {
  font-size: 2.25rem;
  font-weight: 800;
  line-height: 1;
}

.stat-status {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  font-size: 1.15rem;
  font-weight: 600;
  color: var(--on-surface);
}

.status-dot {
  width: 10px;
  height: 10px;
  border-radius: 50%;
  background: var(--outline);
}

.status-dot.tone-good { background: var(--success); box-shadow: 0 0 10px var(--success); }
.status-dot.tone-warn { background: var(--warning); box-shadow: 0 0 10px var(--warning); }
.status-dot.tone-bad { background: var(--error); box-shadow: 0 0 10px var(--error); }

.stat-split {
  color: var(--on-surface-variant);
  font-size: 0.8rem;
}

.queue-banner {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 10px;
  padding: 12px 16px;
  margin-bottom: var(--sp-md);
  border-radius: var(--r-lg);
  border: 1px solid rgba(245, 191, 0, 0.35);
  background: rgba(245, 191, 0, 0.1);
  color: var(--on-surface);
  font-weight: 600;
}

.queue-banner.tone-bad {
  border-color: rgba(255, 180, 171, 0.35);
  background: rgba(147, 0, 10, 0.18);
}

.queue-banner svg {
  flex-shrink: 0;
  color: var(--warning);
}

.queue-banner.tone-bad svg {
  color: var(--error);
}

.queue-banner-link {
  margin-left: auto;
  padding: 4px 0;
  color: var(--primary);
  font-weight: 600;
}

.tabs {
  display: flex;
  gap: 8px;
  margin-bottom: var(--sp-md);
}

.tab-count {
  margin-left: 6px;
  opacity: 0.7;
  font-size: 0.8em;
}

.glass-button.active .tab-count,
.glass-button:disabled .tab-count {
  opacity: 1;
}

.queue-container {
  display: flex;
  gap: 24px;
  align-items: flex-start;
  padding-bottom: 24px;
}

.queue-section {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.queue-section h2 {
  font-size: 1.25rem;
  font-weight: 700;
  color: var(--on-surface);
  border-bottom: 1px solid var(--glass-border);
  padding-bottom: 8px;
  margin: 0;
}

.task-list {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.history-toolbar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px;
  margin-bottom: var(--sp-sm);
}

.history-note {
  margin: 0;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

.error-msg {
  font-size: 0.85rem;
  color: #fca5a5;
  background: rgba(239, 68, 68, 0.1);
  padding: 8px;
  border-radius: 4px;
}

.empty-state {
  margin: 0;
  padding: 24px;
  text-align: center;
  color: var(--text-secondary);
  background: rgba(0, 0, 0, 0.2);
  border-radius: 12px;
  border: 1px dashed var(--glass-border);
}

.spinning {
  animation: spin 1s linear infinite;
}

@media (max-width: 768px) {
  .queue-container {
    flex-direction: column;
    align-items: stretch;
    gap: 16px;
  }

  .queue-section {
    gap: 10px;
  }

  .queue-section h2 {
    font-size: 1.05rem;
    padding-bottom: 4px;
  }

  .stats-bento {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
    margin-bottom: var(--sp-sm);
  }

  .stat-card {
    flex-direction: row;
    align-items: baseline;
    gap: 6px;
    padding: 4px 12px;
    border-radius: var(--r-full);
  }

  .stat-value {
    font-size: 1rem;
  }

  .stat-status {
    font-size: 0.85rem;
    align-self: center;
  }

  .stat-split {
    display: none;
  }

  .tabs {
    margin-bottom: var(--sp-sm);
  }

  .empty-state {
    padding: 12px;
  }
}
</style>
