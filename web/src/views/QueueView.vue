<template>
  <div class="queue-view">
    <div class="content-header">
      <div class="content-heading">
        <h1>Transfers</h1>
        <p class="content-subtitle">Media flow between the Jellyfin server and Telegram cloud storage</p>
      </div>
      <button class="glass-button primary" @click="fetchQueues">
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

    <div class="queue-container">
      <div class="queue-section">
        <h2>Uploads (To Telegram)</h2>
        <div v-if="uploads.length === 0" class="empty-state">
          No active uploads.
        </div>
        <div v-else class="task-list">
          <div v-for="task in uploads" :key="task.id" class="glass-panel task-card">
            <div class="task-info">
              <div class="task-titleblock">
                <h3>{{ task.title || 'Unknown Media' }} ({{ task.year || '' }})</h3>
                <span class="task-direction label-caps">Jellyfin &rarr; Telegram</span>
              </div>
              <div style="display:flex; gap:0.5rem; align-items:center;">
                <span class="badge" :class="task.status">{{ task.status }}</span>
                <button v-if="task.status === 'failed'" @click="retryUpload(task.id)" class="glass-button success btn-sm icon-only" title="Retry" :aria-label="`Retry upload of ${uploadLabel(task)}`" style="background: rgba(16, 185, 129, 0.15); border-color: rgba(16, 185, 129, 0.35); color: #a7f3d0; display: inline-flex; align-items: center; justify-content: center; padding: 4px;">
                  <RefreshCw :size="14" />
                </button>
                <button @click="cancelUpload(task.id)" class="glass-button danger btn-sm icon-only" title="Cancel" :aria-label="`Cancel upload of ${uploadLabel(task)}`">
                  <X :size="14" />
                </button>
              </div>
            </div>
            <div class="progress-bar-container" role="progressbar" aria-valuemin="0" aria-valuemax="100" :aria-valuenow="task.progress || 0" :aria-label="`Upload of ${uploadLabel(task)}`">
              <div class="progress-bar" :style="{ width: (task.progress || 0) + '%' }"></div>
            </div>
            <div class="task-meta">
              <span>{{ task.media_type }}</span>
              <span>{{ task.progress || 0 }}%</span>
            </div>
            <div class="error-msg" v-if="task.error_message">{{ task.error_message }}</div>
          </div>
        </div>
      </div>

      <div class="queue-section">
        <h2>Downloads (To Local Storage)</h2>
        <div v-if="downloads.length === 0" class="empty-state">
          No active downloads.
        </div>
        <div v-else class="task-list">
          <div v-for="task in downloads" :key="task.id" class="glass-panel task-card">
            <div class="task-info">
              <div class="task-titleblock">
                <h3>{{ task.title || 'Collection ID: ' + task.collection_id }}</h3>
                <span v-if="task.version" class="task-version">{{ task.version }}</span>
                <span class="task-direction label-caps">Telegram &rarr; Jellyfin</span>
              </div>
              <div style="display:flex; gap:0.5rem; align-items:center;">
                <span class="badge" :class="task.status">{{ task.status }}</span>
                <button v-if="task.status === 'failed'" @click="retryDownload(task.id)" class="glass-button success btn-sm icon-only" title="Retry" :aria-label="`Retry download of ${downloadLabel(task)}`" style="background: rgba(16, 185, 129, 0.15); border-color: rgba(16, 185, 129, 0.35); color: #a7f3d0; display: inline-flex; align-items: center; justify-content: center; padding: 4px;">
                  <RefreshCw :size="14" />
                </button>
                <button @click="cancelDownload(task.id)" class="glass-button danger btn-sm icon-only" title="Cancel" :aria-label="`Cancel download of ${downloadLabel(task)}`">
                  <X :size="14" />
                </button>
              </div>
            </div>
            <div class="progress-bar-container" role="progressbar" aria-valuemin="0" aria-valuemax="100" :aria-valuenow="task.progress || 0" :aria-label="`Download of ${downloadLabel(task)}`">
              <div class="progress-bar" :style="{ width: (task.progress || 0) + '%' }"></div>
            </div>
            <div class="task-meta">
              <span>{{ task.progress || 0 }}%</span>
            </div>
            <div class="error-msg" v-if="task.error_message">{{ task.error_message }}</div>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted } from 'vue';
import { RefreshCw, X, TriangleAlert } from 'lucide-vue-next';
import { useConfirm } from '../composables/useConfirm';
import { useSystemStatus } from '../composables/useSystemStatus';
import type { LoopState } from '../api/cinegram';

interface UploadTask {
  id: number;
  jellyfin_id: string;
  title: string;
  year: number;
  media_type: string;
  status: string;
  progress: number;
  error_message?: string;
}

interface DownloadTask {
  id: number;
  collection_id: number;
  title?: string;
  version?: string | null;
  status: string;
  progress: number;
  error_message?: string;
}

const uploads = ref<UploadTask[]>([]);
const downloads = ref<DownloadTask[]>([]);
const isLoading = ref(false);
const ask = useConfirm();
const { health, healthError, queuesStopped, refresh: refreshStatus } = useSystemStatus();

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
let pollInterval: any = null;

const uploadLabel = (task: UploadTask) => task.year ? `${task.title || 'Unknown Media'} (${task.year})` : task.title || 'Unknown Media';
const downloadLabel = (task: DownloadTask) => {
  const name = task.title || `collection ${task.collection_id}`;
  return task.version ? `${name} (${task.version})` : name;
};
import { apiUrl } from '../config';

const fetchQueues = async () => {
  isLoading.value = true;
  try {
    const [upRes, downRes] = await Promise.all([
      fetch(`${apiUrl}/uploads/queue`),
      fetch(`${apiUrl}/downloads/queue`)
    ]);
    
    if (upRes.ok) uploads.value = await upRes.json();
    if (downRes.ok) downloads.value = await downRes.json();
  } catch (error) {
    console.error('Error fetching queues:', error);
  } finally {
    isLoading.value = false;
  }
};

const cancelUpload = async (id: number) => {
  if (!(await ask({ title: 'Cancel upload', message: 'Cancel this upload? Files it already finished stay in the library; the one in progress is removed.', confirmLabel: 'Cancel upload', cancelLabel: 'Keep', danger: true }))) return;
  try {
    await fetch(`${apiUrl}/uploads/${id}`, { method: 'DELETE' });
    fetchQueues();
    refreshStatus();
  } catch (err) {
    console.error(err);
  }
};

const retryUpload = async (id: number) => {
  try {
    const res = await fetch(`${apiUrl}/uploads/${id}/retry`, { method: 'POST' });
    if (res.ok) {
      fetchQueues();
      refreshStatus();
    }
  } catch (err) {
    console.error(err);
  }
};

const cancelDownload = async (id: number) => {
  if (!(await ask({ title: 'Cancel download', message: 'Cancel this download task?', confirmLabel: 'Cancel download', cancelLabel: 'Keep', danger: true }))) return;
  try {
    await fetch(`${apiUrl}/downloads/${id}`, { method: 'DELETE' });
    fetchQueues();
    refreshStatus();
  } catch (err) {
    console.error(err);
  }
};

const retryDownload = async (id: number) => {
  try {
    const res = await fetch(`${apiUrl}/downloads/${id}/retry`, { method: 'POST' });
    if (res.ok) {
      fetchQueues();
      refreshStatus();
    }
  } catch (err) {
    console.error(err);
  }
};

onMounted(() => {
  fetchQueues();
  pollInterval = setInterval(fetchQueues, 5000);
});

onUnmounted(() => {
  if (pollInterval) clearInterval(pollInterval);
});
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

.task-titleblock {
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.task-version {
  color: var(--on-surface-variant);
  font-size: 12px;
  overflow-wrap: anywhere;
}

.task-direction {
  color: var(--on-surface-variant);
  opacity: 0.6;
  font-size: 10px;
}

.queue-container {
  display: flex;
  gap: 24px;
  align-items: flex-start;
  padding-bottom: 24px;
}

.queue-section {
  flex: 1;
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
}

.task-list {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.task-card {
  padding: 16px;
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.task-info {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
}

.task-info h3 {
  margin: 0;
  font-size: 1rem;
  color: var(--text-primary);
}

.badge {
  padding: 4px 10px;
  border-radius: var(--r-full);
  font-family: 'Geist', 'Inter', sans-serif;
  font-size: 0.7rem;
  font-weight: 600;
  letter-spacing: 0.04em;
  text-transform: uppercase;
}

.badge.pending { background: rgba(245, 191, 0, 0.15); color: var(--warning); border: 1px solid rgba(245, 191, 0, 0.25); }
.badge.uploading, .badge.downloading { background: rgba(214, 186, 255, 0.15); color: var(--secondary); border: 1px solid rgba(214, 186, 255, 0.25); }
.badge.completed, .badge.success { background: rgba(34, 197, 94, 0.12); color: var(--success); border: 1px solid rgba(34, 197, 94, 0.25); }
.badge.failed { background: rgba(255, 180, 171, 0.12); color: var(--error); border: 1px solid rgba(255, 180, 171, 0.25); }

.progress-bar-container {
  width: 100%;
  height: 8px;
  background: var(--surface-container-highest);
  border-radius: var(--r-full);
  overflow: hidden;
}

.progress-bar {
  height: 100%;
  background: var(--primary);
  border-radius: var(--r-full);
  transition: width 0.3s ease;
}

.task-meta {
  display: flex;
  justify-content: space-between;
  font-size: 0.8rem;
  color: var(--text-secondary);
  text-transform: capitalize;
}

.error-msg {
  font-size: 0.8rem;
  color: #f87171;
  background: rgba(239, 68, 68, 0.1);
  padding: 8px;
  border-radius: 4px;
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

@media (max-width: 768px) {
  .queue-container {
    flex-direction: column;
  }

  .stats-bento {
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 12px;
  }

  .stat-card {
    padding: var(--sp-sm);
  }
}
</style>
