<template>
  <BaseModal :title="`Download Season ${season.season_number}`" :subtitle="seriesTitle" max-width="480px" @close="emit('close')">
    <dl class="season-facts">
      <div>
        <dt>Collections with files</dt>
        <dd>{{ withFiles.length }} ({{ formatBytes(totalSize(withFiles)) }})</dd>
      </div>
      <div>
        <dt>Already on disk</dt>
        <dd>{{ onDisk.length }}<template v-if="onDisk.length"> (downloaded again)</template></dd>
      </div>
      <div>
        <dt>Already queued</dt>
        <dd>{{ alreadyQueued.length }}<template v-if="alreadyQueued.length"> (skipped)</template></dd>
      </div>
      <div class="season-total">
        <dt>To queue</dt>
        <dd>{{ toQueue.length }} ({{ formatBytes(totalSize(toQueue)) }})</dd>
      </div>
    </dl>
    <p v-if="toQueue.length === 0" class="season-note">Nothing to queue: every collection of this season is already queued or has no files.</p>
    <template #footer>
      <button type="button" class="glass-button" @click="emit('close')">Cancel</button>
      <button type="button" class="glass-button primary" :disabled="loading || toQueue.length === 0" @click="enqueue">
        {{ loading ? 'Queueing…' : `Queue ${toQueue.length} ${toQueue.length === 1 ? 'collection' : 'collections'}` }}
      </button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import BaseModal from '../BaseModal.vue'
import { enqueueSeasonDownload } from '../../api/cinegram'
import type { CatalogSeason } from '../../api/cinegram'
import { totalSize } from '../../utils/catalog'
import { formatBytes } from '../../utils/format'
import { useDownloadActivity } from '../../composables/useDownloadActivity'
import { useNotifications, viewInTransfers } from '../../composables/useNotifications'
import { useSystemStatus } from '../../composables/useSystemStatus'

/** Says how many collections a season download queues, how big they are and which are already on disk or queued, before queueing them. */
const props = defineProps<{ seriesId: string; seriesTitle?: string | null; season: CatalogSeason }>()
const emit = defineEmits<{ close: [] }>()

const notify = useNotifications()
const { refresh: refreshStatus } = useSystemStatus()
const activity = useDownloadActivity()
const loading = ref(false)

const withFiles = computed(() =>
  [...props.season.episodes.flatMap(e => e.collections), ...props.season.collections]
    .filter(c => (c.files || []).length > 0))
const isActive = (collectionId: number) => {
  const status = activity?.byCollection.value.get(collectionId)?.status
  return status === 'pending' || status === 'downloading'
}
const alreadyQueued = computed(() => withFiles.value.filter(c => isActive(c.id)))
const toQueue = computed(() => withFiles.value.filter(c => !isActive(c.id)))
const onDisk = computed(() => withFiles.value.filter(c => c.local_path))

onMounted(() => activity?.refresh())

const enqueue = async () => {
  loading.value = true
  try {
    const result = await enqueueSeasonDownload(props.seriesId, props.season.season_number)
    const message = result.message ?? 'Season queued.'
    if (result.status === 'ok') notify.success(message, viewInTransfers)
    else notify.info(message, viewInTransfers)
    refreshStatus()
    activity?.refresh()
    emit('close')
  } catch (err) {
    console.error(err)
    notify.error('Error downloading season.')
  } finally {
    loading.value = false
  }
}
</script>

<style scoped>
.season-facts {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin: 0;
}

.season-facts div {
  display: flex;
  justify-content: space-between;
  gap: 16px;
}

.season-facts dt {
  color: var(--on-surface-variant);
}

.season-facts dd {
  margin: 0;
  font-weight: 600;
  text-align: right;
  font-variant-numeric: tabular-nums;
}

.season-total {
  padding-top: 8px;
  border-top: 1px solid var(--glass-border);
}

.season-note {
  margin: 12px 0 0;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}
</style>
