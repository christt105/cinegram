<template>
  <div class="history">
    <p v-if="items.length === 0" class="empty-state">No finished transfers yet.</p>
    <template v-else>
      <p class="history-count">Showing {{ visible.length }} of {{ items.length }} finished transfers, newest first.</p>
      <ul class="history-list">
        <li v-for="item in visible" :key="keyOf(item)" class="glass-panel history-row">
          <div class="history-head">
            <div class="history-titleblock">
              <span class="history-direction label-caps">{{ directionWords[item.direction].path }}</span>
              <h3 class="history-title">
                <router-link v-if="linkOf(item)" :to="linkOf(item)!" class="task-link">{{ titleOf(item) }}</router-link>
                <template v-else>{{ titleOf(item) }}</template>
              </h3>
              <span v-if="secondary(item)" class="task-version">{{ secondary(item) }}</span>
            </div>
            <span class="badge" :class="item.row.status">{{ statusWords[item.row.status] ?? item.row.status }}</span>
          </div>
          <dl class="history-facts">
            <div><dt>Type</dt><dd>{{ kindLabel(item) }}</dd></div>
            <div><dt>Added</dt><dd>{{ formatServerDate(item.row.created_at) }}</dd></div>
            <div><dt>Finished</dt><dd>{{ item.row.completed_at ? `${formatServerDate(item.row.completed_at)} (${formatAgo(item.row.completed_at, now)})` : 'Not recorded' }}</dd></div>
            <div v-if="durationOf(item.row)"><dt>Took</dt><dd>{{ durationOf(item.row) }}</dd></div>
            <div v-if="item.row.size_bytes"><dt>Size</dt><dd>{{ formatBytes(item.row.size_bytes) }}</dd></div>
          </dl>
          <p v-if="item.row.error_message" class="error-msg">{{ item.row.error_message }}</p>
        </li>
      </ul>
      <button v-if="visible.length < items.length" type="button" class="glass-button show-more" @click="shown += PAGE">
        Show {{ Math.min(PAGE, items.length - visible.length) }} more
      </button>
    </template>
  </div>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { formatBytes } from '../../utils/format'
import {
  directionWords, durationOf, fileNameOf, formatAgo, formatServerDate, keyOf, kindLabel, linkOf, statusWords, titleOf,
} from '../../utils/transfers'
import type { TransferItem } from '../../utils/transfers'

/** Finished transfers of both directions, a page at a time. */
const props = defineProps<{ items: TransferItem[]; now: number }>()

const PAGE = 50
const shown = ref(PAGE)
const visible = computed(() => props.items.slice(0, shown.value))

const secondary = (item: TransferItem) =>
  item.direction === 'download' ? item.row.version : fileNameOf(item.row.path)
</script>

<style scoped src="./task.css"></style>
<style scoped>
.history {
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding-bottom: 24px;
}

.history-count {
  margin: 0;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

.history-list {
  display: flex;
  flex-direction: column;
  gap: 10px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.history-row {
  padding: 12px 16px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.history-head {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 12px;
}

.history-titleblock {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}

.history-direction {
  color: var(--on-surface-variant);
  font-size: 10px;
}

.history-title {
  margin: 0;
  font-size: 0.95rem;
  overflow-wrap: anywhere;
}

.history-facts {
  display: flex;
  flex-wrap: wrap;
  gap: 4px 18px;
  margin: 0;
  font-size: 0.8rem;
}

.history-facts div {
  display: flex;
  gap: 6px;
}

.history-facts dt {
  color: var(--on-surface-variant);
}

.history-facts dd {
  margin: 0;
  color: var(--on-surface);
}

.show-more {
  align-self: center;
}

.empty-state {
  padding: 24px;
  text-align: center;
  color: var(--text-secondary);
  border-radius: 12px;
  border: 1px dashed var(--glass-border);
}
</style>
