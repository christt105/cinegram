<template>
  <div class="catalog-filters" :class="{ stacked }">
    <div v-if="type === 'telegram'" class="filter-group">
      <span v-if="stacked" :id="`${uid}-type`" class="filter-label">Type</span>
      <div class="segmented" role="group" :aria-label="stacked ? undefined : 'Media type'" :aria-labelledby="stacked ? `${uid}-type` : undefined">
        <button type="button" :class="{ active: telegramFilter === 'all' }" :aria-pressed="telegramFilter === 'all'" @click="telegramFilter = 'all'">All</button>
        <button type="button" :class="{ active: telegramFilter === 'movies' }" :aria-pressed="telegramFilter === 'movies'" @click="telegramFilter = 'movies'">Movies</button>
        <button type="button" :class="{ active: telegramFilter === 'series' }" :aria-pressed="telegramFilter === 'series'" @click="telegramFilter = 'series'">Series</button>
      </div>
    </div>
    <div v-if="type === 'telegram'" class="filter-group">
      <span v-if="stacked" :id="`${uid}-presence`" class="filter-label">Jellyfin presence</span>
      <div class="segmented" role="group" :aria-label="stacked ? undefined : 'Jellyfin presence'" :aria-labelledby="stacked ? `${uid}-presence` : undefined">
        <button type="button" :class="{ active: presenceFilter === 'all' }" :aria-pressed="presenceFilter === 'all'" @click="presenceFilter = 'all'">All</button>
        <button type="button" :class="{ active: presenceFilter === 'only_telegram' }" :aria-pressed="presenceFilter === 'only_telegram'" @click="presenceFilter = 'only_telegram'">Only on Telegram</button>
        <button type="button" :class="{ active: presenceFilter === 'in_jellyfin' }" :aria-pressed="presenceFilter === 'in_jellyfin'" @click="presenceFilter = 'in_jellyfin'">Also in Jellyfin</button>
      </div>
    </div>

    <div v-if="type !== 'telegram'" class="filter-group">
      <span v-if="stacked" :id="`${uid}-backup`" class="filter-label">Backup status</span>
      <div class="segmented" role="group" :aria-label="stacked ? undefined : 'Backup status'" :aria-labelledby="stacked ? `${uid}-backup` : undefined">
        <button type="button" :class="{ active: backupFilter === 'all' }" :aria-pressed="backupFilter === 'all'" @click="backupFilter = 'all'">All</button>
        <button type="button" :class="{ active: backupFilter === 'backed_up' }" :aria-pressed="backupFilter === 'backed_up'" @click="backupFilter = 'backed_up'">Backed up</button>
        <button v-if="type === 'series'" type="button" :class="{ active: backupFilter === 'partial' }" :aria-pressed="backupFilter === 'partial'" @click="backupFilter = 'partial'">Partial</button>
        <button type="button" :class="{ active: backupFilter === 'not_backed_up' }" :aria-pressed="backupFilter === 'not_backed_up'" @click="backupFilter = 'not_backed_up'">Not backed up</button>
      </div>
    </div>

    <div class="filter-group">
      <span v-if="stacked" :id="`${uid}-sort`" class="filter-label">Sort by</span>
      <div class="segmented" role="group" :aria-label="stacked ? undefined : 'Sort by'" :aria-labelledby="stacked ? `${uid}-sort` : undefined">
        <button type="button" :class="{ active: sortBy === 'latest_added' }" :aria-pressed="sortBy === 'latest_added'" @click="sortBy = 'latest_added'">Latest</button>
        <button type="button" :class="{ active: sortBy === 'popular' }" :aria-pressed="sortBy === 'popular'" @click="sortBy = 'popular'">Popular</button>
        <button type="button" :class="{ active: sortBy === 'alphabetical' }" :aria-pressed="sortBy === 'alphabetical'" @click="sortBy = 'alphabetical'">A-Z</button>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { useId } from 'vue'
import type { BackupFilter, PresenceFilter, SortBy, TelegramFilter } from './catalogFilters'

/** The type, presence, backup and sort toggles of a catalogue list, inline in a row or stacked with visible labels. */
defineProps<{
  type: 'movies' | 'series' | 'telegram'
  stacked?: boolean
}>()

const sortBy = defineModel<SortBy>('sortBy', { required: true })
const telegramFilter = defineModel<TelegramFilter>('telegramFilter', { required: true })
const presenceFilter = defineModel<PresenceFilter>('presenceFilter', { required: true })
const backupFilter = defineModel<BackupFilter>('backupFilter', { required: true })

const uid = useId()
</script>

<style scoped>
.catalog-filters {
  display: contents;
}

.catalog-filters.stacked {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}

.filter-group {
  display: contents;
}

.stacked .filter-group {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

.filter-label {
  font-size: 0.85rem;
  font-weight: 600;
  color: var(--on-surface-variant);
}

.segmented {
  display: inline-flex;
  gap: 4px;
  padding: 4px;
  background: var(--surface-container-low);
  border: 1px solid var(--glass-border);
  border-radius: var(--r-xl);
}

.stacked .segmented {
  display: flex;
  flex-wrap: wrap;
}

.segmented button {
  padding: 6px 14px;
  border: none;
  background: transparent;
  color: var(--on-surface-variant);
  font-family: 'Geist', 'Inter', sans-serif;
  font-size: 12px;
  font-weight: 600;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  border-radius: var(--r-lg);
  cursor: pointer;
  transition: all 0.2s ease;
  white-space: nowrap;
  min-height: 36px;
}

.stacked .segmented button {
  flex: 1 1 auto;
}

.segmented button:hover {
  color: var(--on-surface);
}

.segmented button.active {
  background: var(--primary);
  color: var(--on-primary);
}

@media (max-width: 768px) {
  .segmented button {
    min-height: 44px;
  }
}
</style>
