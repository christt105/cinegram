<template>
  <div class="maintenance-block">
    <h3 :id="headingId">Forward sources</h3>
    <p class="maintenance-text">Where the files on Telegram were forwarded from, largest first.</p>
    <p v-if="error" class="maintenance-text" role="alert">{{ error }}</p>
    <p v-else-if="!sources" class="maintenance-text">Loading…</p>
    <p v-else-if="sources.length === 0" class="maintenance-text">No files on Telegram yet.</p>
    <div v-else class="table-scroll" role="region" :aria-labelledby="headingId" tabindex="0">
      <table>
        <thead>
          <tr>
            <th scope="col">Name</th>
            <th scope="col" class="phone-hidden">Type</th>
            <th scope="col" class="num">Files</th>
            <th scope="col" class="num">Size</th>
            <th scope="col" class="phone-hidden">Public</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="source in sorted" :key="`${source.type}:${source.source_id}`">
            <th scope="row" class="source-name">
              {{ source.name }}
              <span class="source-meta">{{ typeLabel(source.type) }}, {{ source.public ? 'public' : 'private' }}</span>
            </th>
            <td class="phone-hidden">{{ typeLabel(source.type) }}</td>
            <td class="num">{{ source.files }}</td>
            <td class="num">{{ formatBytes(source.size) }}</td>
            <td class="phone-hidden">{{ source.public ? 'Yes' : 'No' }}</td>
          </tr>
        </tbody>
        <tfoot>
          <tr>
            <th scope="row">Total</th>
            <td class="phone-hidden"></td>
            <td class="num">{{ totals.files }}</td>
            <td class="num">{{ formatBytes(totals.size) }}</td>
            <td class="phone-hidden"></td>
          </tr>
        </tfoot>
      </table>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, ref, useId } from 'vue'
import { fetchForwardSources, type ForwardSource } from '../../api/cinegram'
import { formatBytes } from '../../utils/format'

/** The forward-sources report: files and size per channel or user the catalogue's files came from. */
const sources = ref<ForwardSource[] | null>(null)
const error = ref<string | null>(null)
const headingId = useId()

const TYPE_LABELS: Record<string, string> = { channel: 'Channel', user: 'User', hidden_user: 'Hidden user', owned: 'Own upload', unknown: 'Unknown' }
const typeLabel = (type: string) => TYPE_LABELS[type] ?? type

const sorted = computed(() => [...(sources.value ?? [])].sort((a, b) => b.size - a.size))
const totals = computed(() => (sources.value ?? []).reduce(
  (sum, s) => ({ files: sum.files + s.files, size: sum.size + s.size }), { files: 0, size: 0 }))

onMounted(async () => {
  try {
    sources.value = await fetchForwardSources()
  } catch (e: any) {
    error.value = e.message || 'Forward sources unavailable'
  }
})
</script>

<style scoped src="./maintenance.css"></style>
<style scoped>
.table-scroll {
  max-height: 420px;
  overflow: auto;
  border: 1px solid var(--glass-border);
  border-radius: 12px;
}

.table-scroll:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}

table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.9rem;
}

th,
td {
  padding: 8px 12px;
  text-align: left;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
  white-space: nowrap;
}

thead th {
  position: sticky;
  top: 0;
  background: var(--surface-container);
  color: var(--on-surface-variant);
  font-size: 0.8rem;
  font-weight: 600;
}

tfoot th,
tfoot td {
  position: sticky;
  bottom: 0;
  background: var(--surface-container);
  font-weight: 600;
}

.source-name {
  font-weight: 500;
  white-space: normal;
  overflow-wrap: break-word;
  min-width: 140px;
}

.source-meta {
  display: none;
  font-size: 0.75rem;
  font-weight: 400;
  color: var(--on-surface-variant);
}

.num {
  text-align: right;
  font-variant-numeric: tabular-nums;
}

@media (max-width: 600px) {
  th,
  td {
    padding: 6px 6px;
    white-space: normal;
    font-size: 0.8rem;
  }

  td.num {
    white-space: nowrap;
  }

  .source-name {
    min-width: 0;
  }

  .phone-hidden {
    display: none;
  }

  .source-meta {
    display: block;
  }
}
</style>
