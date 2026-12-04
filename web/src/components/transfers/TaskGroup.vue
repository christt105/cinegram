<template>
  <section class="task-group glass-panel" :aria-labelledby="headingId">
    <div class="group-bar">
      <h3 :id="headingId" class="group-heading">
        <button type="button" class="group-toggle" :aria-expanded="expanded" :aria-controls="contentId" @click="expanded = !expanded">
          <ChevronDown v-if="expanded" :size="18" aria-hidden="true" />
          <ChevronRight v-else :size="18" aria-hidden="true" />
          <span>{{ title }}</span>
        </button>
      </h3>
      <p class="group-summary">{{ summary }}</p>
      <div class="group-actions">
        <router-link v-if="link" :to="link" class="glass-button btn-sm">Open page<span class="sr-only"> of {{ title }}</span></router-link>
        <button v-if="queued.length" type="button" class="glass-button btn-sm danger" @click="emit('cancel-queued', queued)">
          Cancel all queued<span class="sr-only"> {{ words.plural }} of {{ title }}</span>
        </button>
        <button v-if="failed.length" type="button" class="glass-button btn-sm success" @click="emit('retry-failed', failed)">
          Retry all failed<span class="sr-only"> {{ words.plural }} of {{ title }}</span>
        </button>
      </div>
    </div>
    <div v-show="expanded" :id="contentId" class="group-tasks">
      <TaskCard
        v-for="item in items"
        :key="keyOf(item)"
        :item="item"
        :queue-length="queueLength"
        :now="now"
        :heading-level="4"
        @cancel="emit('cancel', $event)"
        @retry="emit('retry', $event)"
      />
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed, ref, useId } from 'vue'
import { ChevronDown, ChevronRight } from 'lucide-vue-next'
import TaskCard from './TaskCard.vue'
import { formatBytes } from '../../utils/format'
import { directionWords, groupTitleOf, keyOf, linkOf } from '../../utils/transfers'
import type { TransferItem } from '../../utils/transfers'

/** Several tasks of one title or season, collapsible, with actions on all its queued or failed ones. */
const props = defineProps<{
  items: TransferItem[]
  queueLength: number
  now: number
  /** Starts expanded; long groups start collapsed. */
  initiallyExpanded: boolean
}>()

const emit = defineEmits<{
  cancel: [item: TransferItem]
  retry: [item: TransferItem]
  'cancel-queued': [items: TransferItem[]]
  'retry-failed': [items: TransferItem[]]
}>()

const headingId = useId()
const contentId = useId()
const expanded = ref(props.initiallyExpanded)

const first = computed(() => props.items[0])
const title = computed(() => groupTitleOf(first.value))
const link = computed(() => linkOf(first.value))
const words = computed(() => directionWords[first.value.direction])
const queued = computed(() => props.items.filter(i => i.row.status === 'pending'))
const failed = computed(() => props.items.filter(i => i.row.status === 'failed'))
const running = computed(() => props.items.filter(i => i.row.status === 'downloading' || i.row.status === 'uploading'))

const summary = computed(() => {
  const parts = [`${props.items.length} ${words.value.plural}`]
  if (running.value.length) parts.push(`${running.value.length} running`)
  if (queued.value.length) parts.push(`${queued.value.length} queued`)
  if (failed.value.length) parts.push(`${failed.value.length} failed`)
  const bytes = props.items.reduce((sum, i) => sum + (i.row.size_bytes ?? 0), 0)
  if (bytes) parts.push(formatBytes(bytes))
  return parts.join(' · ')
})
</script>

<style scoped src="../downloads/buttons.css"></style>
<style scoped>
.task-group {
  padding: 12px;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.group-bar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 12px;
}

.group-heading {
  margin: 0;
  font-size: 1rem;
  flex: 1 1 auto;
  min-width: 0;
}

.group-toggle {
  display: flex;
  align-items: center;
  gap: 6px;
  width: 100%;
  padding: 4px 0;
  border: none;
  background: none;
  color: var(--on-surface);
  font: inherit;
  font-weight: 700;
  text-align: left;
  cursor: pointer;
  overflow-wrap: anywhere;
}

.group-summary {
  margin: 0;
  flex-basis: 100%;
  font-size: 0.8rem;
  color: var(--on-surface-variant);
}

.group-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.group-actions a.glass-button {
  text-decoration: none;
}

.glass-button.danger {
  background: rgba(239, 68, 68, 0.15);
  border-color: rgba(239, 68, 68, 0.35);
  color: #fecaca;
}

.group-tasks {
  display: flex;
  flex-direction: column;
  gap: 10px;
}
</style>
