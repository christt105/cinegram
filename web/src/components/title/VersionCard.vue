<template>
  <article class="version-card glass-panel" :aria-labelledby="headingId">
    <div class="version-head">
      <div class="version-title">
        <h3 :id="headingId" class="version-name">{{ version.name }}</h3>
        <div class="version-badges">
          <span v-if="version.resolution" class="tech-chip">{{ version.resolution }}</span>
          <span v-if="version.hdr" class="tech-chip hdr">{{ version.hdr }}</span>
          <slot name="badges" />
        </div>
      </div>
      <div v-if="$slots.actions" class="version-actions">
        <slot name="actions" />
      </div>
    </div>

    <p class="version-summary">
      <span v-for="part in summaryParts" :key="part">{{ part }}</span>
    </p>

    <slot name="lines" />

    <button
      type="button"
      class="details-toggle"
      :aria-expanded="expanded"
      :aria-controls="detailsId"
      @click="expanded = !expanded"
    >
      <ChevronDown v-if="expanded" :size="16" aria-hidden="true" />
      <ChevronRight v-else :size="16" aria-hidden="true" />
      {{ expanded ? 'Hide details' : 'Show details' }}<span class="sr-only"> of {{ version.name }}</span>
    </button>

    <div v-show="expanded" :id="detailsId" class="version-details">
      <dl class="detail-grid">
        <template v-if="version.fileName">
          <dt>File</dt>
          <dd class="file-name">{{ version.fileName }}</dd>
        </template>
        <template v-if="version.container">
          <dt>Container</dt>
          <dd>{{ version.container.toUpperCase() }}</dd>
        </template>
        <template v-if="version.size">
          <dt>Size</dt>
          <dd>{{ formatSize(version.size) }}</dd>
        </template>
        <template v-if="duration">
          <dt>Duration</dt>
          <dd>{{ duration }}</dd>
        </template>
        <template v-if="videoLine">
          <dt>Video</dt>
          <dd>{{ videoLine }}</dd>
        </template>
        <template v-if="overallBitrate">
          <dt>Bitrate</dt>
          <dd>{{ overallBitrate }}</dd>
        </template>
        <template v-if="!version.probed && version.storedAudioLanguages">
          <dt>Audio</dt>
          <dd>{{ version.storedAudioLanguages }}</dd>
        </template>
        <template v-if="!version.probed && version.storedSubtitleLanguages">
          <dt>Subtitles</dt>
          <dd>{{ version.storedSubtitleLanguages }}</dd>
        </template>
      </dl>

      <template v-if="version.probed">
        <div class="track-group">
          <h4>Audio</h4>
          <ul v-if="version.audio.length" class="track-list">
            <li v-for="(t, i) in version.audio" :key="'a' + i">
              <span class="track-lang">{{ languageLabel(t.language) || 'Unknown language' }}</span>
              <span class="track-meta">{{ [t.codec, t.channels].filter(Boolean).join(' · ') }}</span>
              <span v-if="t.isDefault" class="track-flag">Default</span>
              <span v-if="t.forced" class="track-flag">Forced</span>
              <span v-if="t.title" class="track-title">{{ t.title }}</span>
            </li>
          </ul>
          <p v-else class="muted">No audio tracks.</p>
        </div>
        <div class="track-group">
          <h4>Subtitles</h4>
          <ul v-if="version.subtitles.length" class="track-list">
            <li v-for="(t, i) in version.subtitles" :key="'s' + i">
              <span class="track-lang">{{ languageLabel(t.language) || 'Unknown language' }}</span>
              <span class="track-meta">{{ t.codec }}</span>
              <span v-if="t.forced" class="track-flag">Forced</span>
              <span v-if="t.isDefault" class="track-flag">Default</span>
              <span v-if="t.title" class="track-title">{{ t.title }}</span>
            </li>
          </ul>
          <p v-else class="muted">No subtitles.</p>
        </div>
      </template>
      <p v-else class="muted">{{ hasStoredFields ? 'No technical data for this version; showing the stored fields.' : 'No technical data for this version.' }}</p>

      <slot name="details" />
    </div>
  </article>
</template>

<script setup lang="ts">
import { computed, ref, useId, watch } from 'vue'
import { ChevronDown, ChevronRight } from 'lucide-vue-next'
import type { VersionModel } from '../../utils/versions'
import { formatBitrate, formatDuration, languageLabel } from '../../utils/versions'
import { formatSize } from '../../utils/format'

/** One version of a title (a Jellyfin media source or a Telegram collection), summary first and details on demand. */
const props = defineProps<{
  version: VersionModel
  /** Opens the details, for example while selecting files listed in them. */
  forceOpen?: boolean
}>()

const headingId = useId()
const detailsId = useId()
const expanded = ref(!!props.forceOpen)
watch(() => props.forceOpen, open => { if (open) expanded.value = true })

const duration = computed(() => formatDuration(props.version.durationSeconds))
const overallBitrate = computed(() => formatBitrate(props.version.bitrate))

const videoLine = computed(() => {
  const v = props.version
  const frame = v.width && v.height ? `${v.width}×${v.height}` : null
  return [v.videoCodec, frame, v.hdr, formatBitrate(v.videoBitrate)].filter(Boolean).join(' · ') || null
})

const hasStoredFields = computed(() => {
  const v = props.version
  return !!(v.resolution || v.videoCodec || v.storedAudioLanguages || v.storedSubtitleLanguages)
})

const languagesOf = (tracks: { language: string | null }[]) =>
  [...new Set(tracks.map(t => languageLabel(t.language)).filter(Boolean))].join(', ')

const summaryParts = computed(() => {
  const v = props.version
  const parts: string[] = []
  if (v.videoCodec) parts.push(v.videoCodec)
  if (v.size) parts.push(formatSize(v.size))
  if (duration.value) parts.push(duration.value)
  if (v.probed) {
    if (v.audio.length) {
      const langs = languagesOf(v.audio)
      parts.push(`${v.audio.length} audio${langs ? ` (${langs})` : ''}`)
    }
    if (v.subtitles.length) parts.push(`${v.subtitles.length} ${v.subtitles.length === 1 ? 'subtitle' : 'subtitles'}`)
  } else {
    if (v.storedAudioLanguages) parts.push(`Audio: ${v.storedAudioLanguages}`)
    if (v.storedSubtitleLanguages) parts.push(`Subs: ${v.storedSubtitleLanguages}`)
  }
  return parts
})
</script>

<style scoped>
.version-card {
  display: flex;
  flex-direction: column;
  gap: 0.6rem;
  padding: 1rem 1.25rem;
  border-radius: var(--r-xl);
  min-width: 0;
}
.version-head {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 0.75rem;
  flex-wrap: wrap;
}
.version-title {
  display: flex;
  flex-direction: column;
  gap: 0.4rem;
  min-width: 0;
  flex: 1 1 14rem;
}
.version-name {
  margin: 0;
  font-size: 1.05rem;
  font-weight: 700;
  color: var(--on-surface);
  overflow-wrap: anywhere;
}
.version-badges {
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
  align-items: center;
}
.tech-chip {
  padding: 2px 8px;
  border-radius: var(--r-full);
  font-size: 0.75rem;
  font-weight: 700;
  background: rgba(255, 255, 255, 0.08);
  border: 1px solid rgba(255, 255, 255, 0.15);
  color: var(--on-surface);
}
.tech-chip.hdr {
  background: rgba(245, 191, 0, 0.14);
  border-color: rgba(245, 191, 0, 0.3);
  color: var(--warning);
}
.version-actions {
  display: flex;
  gap: 0.5rem;
  flex-wrap: wrap;
  align-items: center;
}
.version-summary {
  margin: 0;
  display: flex;
  flex-wrap: wrap;
  gap: 0.25rem 0.9rem;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}
.details-toggle {
  align-self: flex-start;
  display: inline-flex;
  align-items: center;
  gap: 0.3rem;
  min-height: 32px;
  padding: 0 0.25rem;
  background: none;
  border: none;
  color: var(--on-surface-variant);
  font: inherit;
  font-size: 0.85rem;
  cursor: pointer;
  border-radius: var(--r-md, 6px);
}
.details-toggle:hover {
  color: var(--on-surface);
}
.version-details {
  display: flex;
  flex-direction: column;
  gap: 0.9rem;
  padding-top: 0.6rem;
  border-top: 1px solid var(--glass-border);
}
.detail-grid {
  display: grid;
  grid-template-columns: max-content 1fr;
  gap: 0.3rem 1rem;
  margin: 0;
  font-size: 0.85rem;
}
.detail-grid dt {
  color: var(--on-surface-variant);
}
.detail-grid dd {
  margin: 0;
  min-width: 0;
  overflow-wrap: anywhere;
}
.track-group h4 {
  margin: 0 0 0.35rem;
  font-size: 0.85rem;
  font-weight: 700;
  color: var(--on-surface-variant);
}
.track-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
  font-size: 0.85rem;
}
.track-list li {
  display: flex;
  flex-wrap: wrap;
  gap: 0.2rem 0.6rem;
  align-items: baseline;
}
.track-lang {
  font-weight: 600;
}
.track-meta,
.track-title {
  color: var(--on-surface-variant);
  overflow-wrap: anywhere;
}
.track-title {
  font-style: italic;
}
.track-flag {
  font-size: 0.7rem;
  font-weight: 700;
  padding: 1px 6px;
  border-radius: var(--r-full);
  background: rgba(96, 165, 250, 0.14);
  color: #93c5fd;
}
.muted {
  margin: 0;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

@media (max-width: 768px) {
  .version-card {
    padding: 0.9rem 1rem;
  }
  .version-actions {
    width: 100%;
  }
}
</style>
