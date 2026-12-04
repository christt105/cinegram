<template>
  <article class="glass-panel task-card" :aria-labelledby="headingId">
    <div class="task-info">
      <div class="task-titleblock">
        <component :is="`h${headingLevel}`" :id="headingId" class="task-title">
          <router-link v-if="link" :to="link" class="task-link">{{ title }}</router-link>
          <template v-else>{{ title }}</template>
        </component>
        <span v-if="item.direction === 'download' && item.row.version" class="task-version">{{ item.row.version }}</span>
        <template v-if="item.direction === 'upload'">
          <span class="task-version">{{ fileNameOf(item.row.path) }}</span>
          <span class="task-path">{{ item.row.path }}</span>
        </template>
      </div>
      <div class="task-actions">
        <span class="badge" :class="item.row.status">{{ statusWords[item.row.status] ?? item.row.status }}</span>
        <button v-if="item.row.status === 'failed'" type="button" class="glass-button success btn-sm icon-only" title="Retry" :aria-label="`Retry ${words.noun} of ${label}`" @click="emit('retry', item)">
          <RefreshCw :size="14" aria-hidden="true" />
        </button>
        <button type="button" class="glass-button danger btn-sm icon-only" title="Cancel" :aria-label="`Cancel ${words.noun} of ${label}`" @click="emit('cancel', item)">
          <X :size="14" aria-hidden="true" />
        </button>
      </div>
    </div>
    <div class="progress-bar-container" role="progressbar" aria-valuemin="0" aria-valuemax="100" :aria-valuenow="item.row.progress || 0" :aria-label="`${capitalized} of ${label}`">
      <div class="progress-bar" :style="{ width: (item.row.progress || 0) + '%' }"></div>
    </div>
    <ul class="task-facts">
      <li>{{ kindLabel(item) }}</li>
      <li v-if="item.row.size_bytes">{{ formatBytes(item.row.size_bytes) }}</li>
      <li v-if="item.row.queue_position != null">Position {{ item.row.queue_position }} of {{ queueLength }}</li>
      <li>Added {{ formatAgo(item.row.created_at, now) }} ({{ formatServerDate(item.row.created_at) }})</li>
      <li class="task-progress">{{ item.row.progress || 0 }} %</li>
    </ul>
    <p v-if="item.row.error_message" class="error-msg">{{ item.row.error_message }}</p>
  </article>
</template>

<script setup lang="ts">
import { computed, useId } from 'vue'
import { RefreshCw, X } from 'lucide-vue-next'
import { formatBytes } from '../../utils/format'
import {
  directionWords, fileNameOf, formatAgo, formatServerDate, kindLabel, linkOf, statusWords, titleOf,
} from '../../utils/transfers'
import type { TransferItem } from '../../utils/transfers'

/** One queued, running or failed transfer: what it is, its size, place in the queue and when it was added. */
const props = withDefaults(defineProps<{
  item: TransferItem
  /** How many tasks of its direction are pending or running. */
  queueLength: number
  now: number
  headingLevel?: 3 | 4
}>(), { headingLevel: 3 })

const emit = defineEmits<{ cancel: [item: TransferItem]; retry: [item: TransferItem] }>()

const headingId = useId()
const title = computed(() => titleOf(props.item))
const link = computed(() => linkOf(props.item))
const words = computed(() => directionWords[props.item.direction])
const capitalized = computed(() => words.value.noun[0].toUpperCase() + words.value.noun.slice(1))
const label = computed(() => {
  const item = props.item
  if (item.direction === 'download' && item.row.version) return `${title.value} (${item.row.version})`
  if (item.direction === 'upload') return `${title.value} (${fileNameOf(item.row.path)})`
  return title.value
})
</script>

<style scoped src="../downloads/buttons.css"></style>
<style scoped src="./task.css"></style>
