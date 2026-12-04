<template>
  <div class="jf-seasons">
    <div class="jf-seasons-bar">
      <p class="jf-count">{{ seasonCountLabel }}</p>
      <button type="button" class="glass-button primary" @click="emit('upload', series, 'series')">
        <UploadCloud :size="16" aria-hidden="true" /> Upload Full Series
      </button>
    </div>

    <section v-for="season in series.seasons" :key="season.Id" class="season-block" :aria-labelledby="`jf-season-${season.Id}`">
      <div class="season-header">
        <h3 :id="`jf-season-${season.Id}`">{{ season.Name }}</h3>
        <button type="button" class="glass-button primary" @click="emit('upload', season, 'series')">
          <UploadCloud :size="16" aria-hidden="true" /> Upload Season<span class="sr-only">: {{ season.Name }}</span>
        </button>
      </div>

      <ul class="episode-list">
        <li v-for="ep in season.episodes" :key="ep.Id" class="episode-item glass-panel">
          <div class="ep-info">
            <strong class="ep-code">E{{ ep.IndexNumber }}</strong>
            <span class="ep-name">{{ ep.Name }}</span>
          </div>
          <ul class="ep-sources">
            <li v-for="ms in sourcesOf(ep)" :key="ms.Id" class="ep-source">
              <div class="ep-source-info">
                <span v-if="sourcesOf(ep).length > 1" class="ep-source-name" :title="ms.Name">{{ ms.Name || 'Version' }}</span>
                <span class="ep-source-detail">{{ summaryOf(ms) }}</span>
                <CopyMark :check="checkOf(ms)" />
              </div>
              <button
                type="button"
                class="glass-button primary btn-sm icon-only"
                :title="sourcesOf(ep).length > 1 ? 'Upload Version' : 'Upload Episode'"
                :aria-label="sourcesOf(ep).length > 1 ? `Upload ${episodeCode(season, ep)} (${ms.Name || 'Version'})` : `Upload ${episodeCode(season, ep)}`"
                @click="sourcesOf(ep).length > 1 ? emit('upload', ep, 'series', ms.Path) : emit('upload', ep, 'series')"
              >
                <UploadCloud :size="16" aria-hidden="true" />
              </button>
            </li>
          </ul>
        </li>
      </ul>
    </section>
  </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { UploadCloud } from 'lucide-vue-next'
import type { UploadedFileCheck } from '../../api/titles'
import { versionFromJellyfin, formatDuration } from '../../utils/versions'
import { formatSize } from '../../utils/format'
import CopyMark from './CopyMark.vue'

/** The seasons and episodes of a Jellyfin series with every file's details, copy mark and upload buttons. */
const props = defineProps<{
  series: any
  checkOf: (source: any) => UploadedFileCheck | undefined
}>()

const emit = defineEmits<{ upload: [target: any, mediaType: string, forcePath?: string] }>()

const pad = (n: number | undefined) => (n ?? 0).toString().padStart(2, '0')
const episodeCode = (season: any, ep: any) => `S${pad(season.IndexNumber ?? ep.ParentIndexNumber)}E${pad(ep.IndexNumber)}`

const sourcesOf = (ep: any): any[] => ep.MediaSources?.length ? ep.MediaSources : [{ Id: ep.Id, Path: ep.Path }]

const summaryOf = (ms: any) => {
  const v = versionFromJellyfin(ms)
  return [v.resolution, v.hdr, v.videoCodec, v.size ? formatSize(v.size) : null, formatDuration(v.durationSeconds)]
    .filter(Boolean)
    .join(' · ')
}

const seasonCountLabel = computed(() => {
  const seasons = props.series.seasons?.length ?? 0
  const episodes = (props.series.seasons || []).reduce((n: number, s: any) => n + (s.episodes?.length ?? 0), 0)
  return `${seasons} ${seasons === 1 ? 'season' : 'seasons'}, ${episodes} ${episodes === 1 ? 'episode' : 'episodes'} with a file`
})
</script>

<style scoped src="../item-detail/buttons.css"></style>
<style scoped>
.jf-seasons {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}
.jf-seasons-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
}
.jf-count {
  margin: 0;
  color: var(--on-surface-variant);
  font-size: 0.9rem;
}
.season-block {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  background: rgba(255, 255, 255, 0.02);
  border-radius: 12px;
  padding: 1.25rem;
}
.season-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
  padding-bottom: 0.5rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.1);
}
.season-header h3 {
  margin: 0;
  font-size: 1.3rem;
}
.episode-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
  gap: 0.75rem;
}
.episode-item {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  padding: 0.9rem 1rem;
  border-radius: var(--r-lg);
  min-width: 0;
}
.ep-info {
  display: flex;
  gap: 0.5rem;
  align-items: baseline;
  min-width: 0;
}
.ep-code {
  color: var(--jellyfin-blue);
}
.ep-name {
  font-weight: 500;
  overflow-wrap: anywhere;
}
.ep-sources {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}
.ep-source {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.75rem;
}
.ep-source-info {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  min-width: 0;
}
.ep-source-name {
  font-size: 0.8rem;
  font-weight: 700;
  overflow-wrap: anywhere;
}
.ep-source-detail {
  font-size: 0.75rem;
  color: var(--on-surface-variant);
}
.icon-only {
  min-width: 36px;
  min-height: 36px;
  justify-content: center;
  flex-shrink: 0;
}

@media (max-width: 768px) {
  .episode-list {
    grid-template-columns: 1fr;
  }
  .season-block {
    padding: 1rem 0.75rem;
  }
  .icon-only {
    min-width: 44px;
    min-height: 44px;
  }
}
</style>
