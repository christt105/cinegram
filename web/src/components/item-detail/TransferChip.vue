<template>
  <span v-if="task" class="transfer-chip" :class="task.status">
    <LoaderCircle v-if="task.status === 'downloading'" :size="12" class="spinning" aria-hidden="true" />
    <Clock v-else-if="task.status === 'pending'" :size="12" aria-hidden="true" />
    <TriangleAlert v-else :size="12" aria-hidden="true" />
    {{ activityLabel(task) }}
  </span>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { Clock, LoaderCircle, TriangleAlert } from 'lucide-vue-next'
import { activityLabel, useDownloadActivity } from '../../composables/useDownloadActivity'

/** Whether a collection is queued, downloading or failed to download, from the page's download activity. */
const props = defineProps<{ collectionId: number }>()

const activity = useDownloadActivity()
const task = computed(() => activity?.byCollection.value.get(props.collectionId) ?? null)
</script>

<style scoped>
.transfer-chip {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  width: fit-content;
  padding: 2px 8px;
  border-radius: var(--r-full);
  font-size: 0.75rem;
  font-weight: 600;
  font-variant-numeric: tabular-nums;
}

.transfer-chip.pending { background: rgba(245, 191, 0, 0.15); color: var(--warning); border: 1px solid rgba(245, 191, 0, 0.3); }
.transfer-chip.downloading { background: rgba(214, 186, 255, 0.15); color: var(--secondary); border: 1px solid rgba(214, 186, 255, 0.3); }
.transfer-chip.failed { background: rgba(255, 180, 171, 0.12); color: var(--error); border: 1px solid rgba(255, 180, 171, 0.3); }

.spinning {
  animation: spin 1s linear infinite;
}

@media (prefers-reduced-motion: reduce) {
  .spinning { animation: none; }
}
</style>
