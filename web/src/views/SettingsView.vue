<template>
  <div class="settings-container" style="max-width: 1000px; margin: 0 auto; padding: 2rem;">
    <h1>System</h1>
    
    <div class="settings-grid" style="display: grid; grid-template-columns: repeat(auto-fit, minmax(300px, 1fr)); gap: 1.5rem; margin-top: 1.5rem;">
      <SystemHealthCard />

      <!-- Connection Status Card -->
      <div class="glass-panel settings-card" style="padding: 1.5rem; display: flex; flex-direction: column; gap: 1rem;">
        <h2>Connection Status</h2>
        <div class="status-item" style="display: flex; justify-content: space-between; border-bottom: 1px solid rgba(255,255,255,0.05); padding-bottom: 0.5rem;">
          <span class="label" style="color: var(--text-secondary);">Jellyfin URL:</span>
          <span class="value" style="font-family: monospace;">{{ jellyfinUrl ?? 'Not configured' }}</span>
        </div>
        <div class="status-item" style="display: flex; justify-content: space-between; border-bottom: 1px solid rgba(255,255,255,0.05); padding-bottom: 0.5rem;">
          <span class="label" style="color: var(--text-secondary);">Jellyfin Auth:</span>
          <span class="value" :class="jellyfinAuth.className">{{ jellyfinAuth.label }}</span>
        </div>
        <div class="status-item" style="display: flex; justify-content: space-between; border-bottom: 1px solid rgba(255,255,255,0.05); padding-bottom: 0.5rem;">
          <span class="label" style="color: var(--text-secondary);">API URL:</span>
          <span class="value" style="font-family: monospace;">{{ apiUrl }}</span>
        </div>
      </div>

      <LibraryStatsCard :jellyfin-items="jellyfinItems" :telegram-movies="telegramMovies" :telegram-series="telegramSeries" />

      <!-- About Card -->
      <div class="glass-panel settings-card" style="padding: 1.5rem; display: flex; flex-direction: column; gap: 1rem;">
        <h2>About</h2>
        <div class="status-item" style="display: flex; justify-content: space-between; border-bottom: 1px solid rgba(255,255,255,0.05); padding-bottom: 0.5rem;">
          <span class="label" style="color: var(--text-secondary);">Version:</span>
          <span class="value" style="font-family: monospace;">{{ appVersion }}</span>
        </div>
        <p style="color: var(--text-secondary); font-size: 0.95rem; margin: 0;">
          Cinegram is open source. Report issues or contribute on GitHub.
        </p>
        <a
          class="glass-button"
          href="https://github.com/christt105/cinegram"
          target="_blank"
          rel="noopener noreferrer"
          style="display: inline-flex; align-items: center; justify-content: center; gap: 0.5rem; padding: 0.6rem 1rem; text-decoration: none; align-self: flex-start;"
        >
          <Github :size="18" /> View on GitHub
        </a>
      </div>

      <!-- Maintenance and Anomalies Card -->
      <div class="glass-panel settings-card" style="grid-column: 1 / -1; margin-top: 1.5rem; padding: 1.5rem;">
        <h2 style="margin-bottom: 1.25rem;">Maintenance</h2>
        <div class="maintenance-tools">
          <DatabaseBackup />
          <ForwardSourcesTable />
        </div>

        <h3 class="anomalies-heading">Anomalies</h3>
        <p style="color: var(--text-secondary); margin-bottom: 1.5rem; font-size: 0.95rem;">
          Collections or files that could not be correctly matched to any TMDB movie or series are shown here (orphaned records/anomalies).
        </p>

        <div v-if="loadingOrphans" class="loading-text" style="color: var(--text-secondary);">Loading anomalies...</div>
        <div v-else-if="orphans.length === 0" class="success-text" style="display: flex; align-items: center; gap: 0.5rem; color: #4ade80; font-weight: 600;">
          <Check :size="18" aria-hidden="true" /> No anomalies or orphaned collections found in the database!
        </div>
        <div v-else class="orphans-section" style="display: flex; flex-direction: column; gap: 1rem;">
          <!-- Batch Actions Toolbar -->
          <div class="batch-toolbar glass-panel" style="padding: 0.75rem 1.25rem; display: flex; justify-content: space-between; align-items: center; gap: 1rem; flex-wrap: wrap; background: rgba(255, 255, 255, 0.03); border-radius: 12px; border-color: rgba(255,255,255,0.08);">
            <label style="display: flex; align-items: center; gap: 0.75rem; min-height: 24px; cursor: pointer;">
              <input type="checkbox" :checked="isAllSelected" aria-label="Select all orphaned collections" @change="toggleSelectAll" style="width: 18px; height: 18px; cursor: pointer; accent-color: var(--jellyfin-blue);" />
              <span style="font-size: 0.95rem; font-weight: 500;">
                Selected: <strong style="color: var(--jellyfin-blue);">{{ selectedOrphanIds.length }}</strong> of <strong>{{ orphans.length }}</strong>
              </span>
            </label>
            
            <div style="display: flex; gap: 0.75rem;">
              <button @click="batchDialogOpen = true" :disabled="selectedOrphanIds.length === 0" class="glass-button" style="background: rgba(214, 186, 255, 0.14); border-color: rgba(214, 186, 255, 0.30); color: #d6baff; padding: 6px 12px; font-size: 0.85rem; border-radius: 8px;" :style="{ opacity: selectedOrphanIds.length === 0 ? 0.5 : 1 }">
                <Search :size="16" aria-hidden="true" /> Batch Identify
              </button>
              <button @click="deleteBatch" :disabled="selectedOrphanIds.length === 0" class="glass-button danger" style="background: rgba(255, 180, 171, 0.12); border-color: rgba(255, 180, 171, 0.30); color: #ffb4ab; padding: 6px 12px; font-size: 0.85rem; border-radius: 8px;" :style="{ opacity: selectedOrphanIds.length === 0 ? 0.5 : 1 }">
                <Trash2 :size="16" aria-hidden="true" /> Batch Delete
              </button>
            </div>
          </div>

          <!-- Orphans List -->
          <div class="orphans-list" style="display: flex; flex-direction: column; gap: 0.75rem;">
            <div v-for="orphan in orphans" :key="orphan.id" class="orphan-item glass-panel">
              <div class="orphan-header">
                <label class="orphan-checkbox-wrapper">
                  <input type="checkbox" :value="orphan.id" v-model="selectedOrphanIds" :aria-label="`Select ${orphan.name}`" style="width: 18px; height: 18px; cursor: pointer; accent-color: var(--jellyfin-blue);" />
                </label>
                <div class="orphan-details">
                  <strong style="color: #ffb4ab; font-size: 1.05rem;">{{ orphan.name }}</strong>
                  <span style="font-size: 0.85rem; color: #a1a1aa;">
                    Collection ID: {{ orphan.id }} | Quality: {{ orphan.quality || 'Auto' }} | {{ orphan.files_count }} files
                  </span>
                  <ul style="margin: 0.5rem 0 0 1rem; padding: 0; font-size: 0.85rem; color: #a1a1aa;">
                    <li v-for="file in orphan.files" :key="file.id" style="list-style-type: square; margin-bottom: 0.25rem;">
                      {{ file.filename }} <span style="color: #a1a1aa;">({{ (file.filesize / (1024 * 1024)).toFixed(1) }} MB)</span>
                    </li>
                  </ul>
                </div>
              </div>
              
              <div class="orphan-actions">
                <button @click="openIdentifyModal(orphan)" class="glass-button" :aria-label="`Identify ${orphan.name}`" style="background: rgba(214, 186, 255, 0.14); border-color: rgba(214, 186, 255, 0.30); color: #d6baff; padding: 6px 12px; font-size: 0.85rem; border-radius: 8px;">
                  <Search :size="16" aria-hidden="true" /> Identify
                </button>
                <button @click="deleteOrphan(orphan.id)" class="glass-button danger" :aria-label="`Delete ${orphan.name}`" style="background: rgba(255, 180, 171, 0.12); border-color: rgba(255, 180, 171, 0.30); color: #ffb4ab; padding: 6px 12px; font-size: 0.85rem; border-radius: 8px;">
                  <Trash2 :size="16" aria-hidden="true" /> Delete
                </button>
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>

    <TmdbIdDialog
      v-if="batchDialogOpen"
      title="Batch identify"
      :description="`Link the ${selectedOrphanIds.length} selected ${selectedOrphanIds.length === 1 ? 'collection' : 'collections'} to one TMDB movie or series.`"
      :busy="identifyingBatch"
      ask-media-type
      @close="batchDialogOpen = false"
      @submit="identifyBatch"
    />

    <!-- TMDB Search Modal -->
    <BaseModal v-if="searchModalOpen" title="Search in TMDB" @close="searchModalOpen = false">
      <div style="color: #a1a1aa; font-size: 0.85rem; word-break: break-all;">
        Identifying: <strong style="color: #ffb4ab;">{{ activeOrphanName }}</strong>
      </div>

      <TmdbSearchPanel media-type="multi" :initial-query="searchQuery" search-on-mount :select-disabled="identifying" @select="selectTMDBResult" />

      <template #footer>
        <button @click="searchModalOpen = false" class="glass-button">Close</button>
      </template>
    </BaseModal>
  </div>
</template>

<script setup lang="ts">
import { ref, onMounted, computed } from 'vue';
import { Github, Check, Search, Trash2 } from 'lucide-vue-next';
import BaseModal from '../components/BaseModal.vue';
import SystemHealthCard from '../components/settings/SystemHealthCard.vue';
import TmdbSearchPanel from '../components/tmdb/TmdbSearchPanel.vue';
import LibraryStatsCard from '../components/settings/LibraryStatsCard.vue';
import DatabaseBackup from '../components/settings/DatabaseBackup.vue';
import ForwardSourcesTable from '../components/settings/ForwardSourcesTable.vue';
import TmdbIdDialog from '../components/settings/TmdbIdDialog.vue';
import type { TmdbSearchResult } from '../composables/useTmdbSearch';

const props = defineProps<{
  jellyfinItems: any[];
  telegramMovies: any[];
  telegramSeries: any[];
}>();

import { apiUrl, jellyfinProxyUrl, appVersion } from '../config';
import { useNotifications } from '../composables/useNotifications';
import { useConfirm } from '../composables/useConfirm';
import { useSystemStatus } from '../composables/useSystemStatus';

const notify = useNotifications();
const ask = useConfirm();
const { status, refresh: refreshStatus } = useSystemStatus();

const jellyfinAuth = computed(() => {
  const jellyfin = status.value?.jellyfin;
  if (!jellyfin) return { label: 'Checking…', className: '' };
  if (!jellyfin.configured) return { label: 'Missing URL or token', className: 'error-text' };
  if (!jellyfin.reachable) return { label: 'Unreachable', className: 'warning-text' };
  return jellyfin.authenticated
    ? { label: 'Authenticated', className: 'success-text' }
    : { label: 'Token rejected', className: 'error-text' };
});

const jellyfinUrl = ref<string | null>(null);

const fetchJellyfinUrl = async () => {
  try {
    const res = await fetch(jellyfinProxyUrl);
    if (res.ok) jellyfinUrl.value = (await res.json()).url;
  } catch (err) {
    console.error(err);
  }
};

const orphans = ref<any[]>([]);
const loadingOrphans = ref(true);
const selectedOrphanIds = ref<number[]>([]);

const isAllSelected = computed(() => {
  return orphans.value.length > 0 && selectedOrphanIds.value.length === orphans.value.length;
});

const toggleSelectAll = (e: any) => {
  if (e.target.checked) {
    selectedOrphanIds.value = orphans.value.map(o => o.id);
  } else {
    selectedOrphanIds.value = [];
  }
};

const fetchOrphans = async () => {
  loadingOrphans.value = true;
  selectedOrphanIds.value = [];
  try {
    const res = await fetch(`${apiUrl}/maintenance/orphans`);
    if (res.ok) {
      orphans.value = await res.json();
    }
  } catch (err) {
    console.error(err);
  } finally {
    loadingOrphans.value = false;
  }
};

const searchModalOpen = ref(false);
const searchQuery = ref("");
const identifying = ref(false);
const activeOrphanId = ref<number | null>(null);
const activeOrphanName = ref("");

const openIdentifyModal = (orphan: any) => {
  activeOrphanId.value = orphan.id;
  activeOrphanName.value = orphan.name;
  
  // Clean up name for search query (remove tags like [1080p], .zip, etc.)
  let cleanQuery = orphan.name
    .replace(/\[.*?\]/g, "")
    .replace(/\(.*?\)/g, "")
    .replace(/\.(zip|7z|rar|mkv|mp4|avi)$/i, "")
    .replace(/[-_]+/g, " ")
    .trim();
    
  searchQuery.value = cleanQuery;
  searchModalOpen.value = true;
};

const selectTMDBResult = async (result: TmdbSearchResult) => {
  if (!activeOrphanId.value) return;
  identifying.value = true;
  try {
    const res = await fetch(`${apiUrl}/collections/${activeOrphanId.value}/identify`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ tmdb_id: result.id, media_type: result.media_type })
    });
    if (res.ok) {
      notify.success(`Collection successfully linked to "${result.title}" (${result.year})`);
      searchModalOpen.value = false;
      fetchOrphans();
      refreshStatus();
    } else {
      const txt = await res.text();
      notify.error("Error identifying: " + txt);
    }
  } catch (err) {
    console.error(err);
    notify.error("Connection error.");
  } finally {
    identifying.value = false;
  }
};

const batchDialogOpen = ref(false);
const identifyingBatch = ref(false);

const identifyBatch = async (tmdbId: number, mediaType?: 'movie' | 'tv') => {
  if (selectedOrphanIds.value.length === 0) return;
  identifyingBatch.value = true;
  try {
    const res = await fetch(`${apiUrl}/maintenance/identify-batch`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        collection_ids: selectedOrphanIds.value,
        tmdb_id: tmdbId,
        media_type: mediaType
      })
    });
    if (res.ok) {
      const { results } = await res.json() as { results: { status: string }[] };
      const failed = results.filter(r => r.status !== "success").length;
      if (failed > 0) notify.error(`${failed} of ${results.length} collections could not be identified.`);
      else notify.success("Batch identification completed successfully.");
      batchDialogOpen.value = false;
      fetchOrphans();
      refreshStatus();
    } else {
      notify.error("Error processing batch.");
    }
  } catch (err) {
    console.error(err);
    notify.error("Connection error.");
  } finally {
    identifyingBatch.value = false;
  }
};

const deleteBatch = async () => {
  if (selectedOrphanIds.value.length === 0) return;
  if (!(await ask({ title: 'Delete collections', message: `Are you sure you want to delete the ${selectedOrphanIds.value.length} selected collections at once? This action is permanent.`, confirmLabel: 'Delete', danger: true }))) return;
  
  try {
    const res = await fetch(`${apiUrl}/maintenance/delete-batch`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        collection_ids: selectedOrphanIds.value
      })
    });
    if (res.ok) {
      notify.success("Batch deletion completed.");
      fetchOrphans();
      refreshStatus();
    } else {
      notify.error("Error deleting batch.");
    }
  } catch (err) {
    console.error(err);
    notify.error("Connection error.");
  }
};

const deleteOrphan = async (colId: number) => {
  if (!(await ask({ title: 'Delete collection', message: 'Are you sure you want to delete this orphaned collection from the database? Its file references will also be removed.', confirmLabel: 'Delete', danger: true }))) return;
  try {
    const res = await fetch(`${apiUrl}/collections/${colId}`, {
      method: "DELETE"
    });
    if (res.ok) {
      notify.success("Orphaned collection deleted.");
      fetchOrphans();
      refreshStatus();
    } else {
      notify.error("Error deleting.");
    }
  } catch (err) {
    console.error(err);
  }
};

onMounted(() => {
  fetchOrphans();
  fetchJellyfinUrl();
});
</script>

<style scoped>
.maintenance-tools {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 2fr);
  gap: 1.5rem;
  margin-bottom: 2rem;
}

.anomalies-heading {
  margin: 0 0 0.5rem;
  font-size: 1.05rem;
}

@media (max-width: 900px) {
  .maintenance-tools {
    grid-template-columns: minmax(0, 1fr);
  }
}

.orphan-item {
  min-width: 0;
  padding: 1rem;
  background: rgba(0, 0, 0, 0.2);
  display: flex;
  flex-direction: column;
  gap: 1rem;
  border-radius: 12px;
  border: 1px solid rgba(255, 255, 255, 0.05);
}

.orphan-header {
  display: flex;
  align-items: flex-start;
  gap: 1rem;
  width: 100%;
}

.orphan-checkbox-wrapper {
  display: flex;
  align-self: flex-start;
  padding: 3px;
  cursor: pointer;
}

.orphan-details {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  flex-grow: 1;
  min-width: 0;
  overflow-wrap: anywhere;
}

.orphan-actions {
  display: flex;
  gap: 0.5rem;
  width: 100%;
  justify-content: flex-end;
  border-top: 1px solid rgba(255, 255, 255, 0.05);
  padding-top: 0.75rem;
}

.orphan-actions button {
  flex: 1;
  max-width: 150px;
  text-align: center;
  justify-content: center;
}

@media (min-width: 640px) {
  .orphan-item {
    flex-direction: row;
    align-items: center;
    gap: 1.25rem;
  }
  
  .orphan-actions {
    width: auto;
    border-top: none;
    padding-top: 0;
    justify-content: flex-start;
  }
  
  .orphan-actions button {
    flex: none;
  }
}
</style>

