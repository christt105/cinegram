<template>
  <article class="media-card glass-panel">
    <div class="media-image-container">
      <img :src="media.coverUrl" alt="" class="media-image" v-if="media.coverUrl" />
      <div v-else class="media-image-fallback">
        <Clapperboard :size="40" />
      </div>

      <div v-if="telegramView" class="status-badge collections" aria-hidden="true">
        <Layers :size="12" />
        {{ media.collectionCount || 0 }}
      </div>
      <div class="status-badge" :class="badge.tone" aria-hidden="true">
        <component :is="badge.icon" :size="12" :class="{ spinning: media.upload === 'uploading' }" />
        {{ badge.text }}
      </div>

      <span v-if="showType" class="type-chip label-caps" aria-hidden="true">{{ media.type }}</span>

      <div class="media-overlay" aria-hidden="true">
        <span class="overlay-btn label-caps">
          <Info :size="14" /> View Details
        </span>
      </div>
    </div>

    <div class="media-content">
      <h2 class="media-title">
        <router-link :to="detailPath" class="media-link">
          {{ media.title || 'Unknown Title' }}<span class="sr-only">, {{ statusText }}</span>
        </router-link>
      </h2>
      <div class="media-meta">
        <span class="media-year">{{ media.year || '—' }}</span>
        <span class="media-quality label-caps" v-if="media.resolutions && media.resolutions.length">
          {{ media.resolutions[0] }}
        </span>
      </div>
      <div v-if="telegramView && media.totalSize" class="media-copy">
        <span>{{ formatSize(media.totalSize) }}</span>
        <span v-if="media.latestCopy">Copy {{ formatDay(media.latestCopy) }}</span>
      </div>
      <router-link v-if="media.telegramPath" :to="media.telegramPath" class="telegram-link label-caps">
        <Send :size="12" aria-hidden="true" /> Telegram card<span class="sr-only">: {{ media.title || 'Unknown Title' }}</span>
      </router-link>
    </div>
  </article>
</template>

<script lang="ts">
export type BackupState = 'backed_up' | 'partial' | 'none';
export type UploadState = 'queued' | 'uploading';
</script>

<script setup lang="ts">
import { computed } from 'vue';
import type { Component } from 'vue';
import { CheckCircle, CircleDashed, CircleOff, CircleSlash, Clock, Cloud, Info, Clapperboard, Layers, LoaderCircle, MonitorPlay, Send } from 'lucide-vue-next';
import type { Media } from '../api/jellyfin';
import type { CatalogSeason } from '../api/cinegram';
import { formatDay, formatSize } from '../utils/format';
import { titlePath } from '../api/titles';

interface UIMedia extends Media {
  isOnTelegram?: boolean;
  isInJellyfin?: boolean;
  seasons?: CatalogSeason[];
  rawId?: number;
  collectionCount?: number;
  backup?: BackupState;
  episodesBacked?: number;
  episodesTotal?: number;
  upload?: UploadState | null;
  telegramPath?: string;
  totalSize?: number;
  latestCopy?: string | null;
}

const props = withDefaults(defineProps<{
  media: UIMedia,
  telegramView?: boolean,
  showType?: boolean
}>(), {
  telegramView: false,
  showType: false
});

defineEmits(['delete', 'download-all', 'download-season', 'download-episode', 'upload']);

const detailPath = computed(() => {
  if (props.media.tmdbId != null) return titlePath(props.media.type === 'movie' ? 'movie' : 'tv', props.media.tmdbId);
  const typeParam = props.media.type === 'movie' ? 'movies' : 'series';
  return props.media.id.startsWith('tg-')
    ? `/item/${typeParam}/${props.media.rawId}`
    : `/jellyfin/${typeParam}/${props.media.id}`;
});

const badge = computed((): { text: string; tone: string; icon: Component } => {
  const m = props.media;
  if (props.telegramView) {
    return m.isInJellyfin
      ? { text: 'Also in Jellyfin', tone: 'in-jellyfin', icon: MonitorPlay }
      : { text: 'Only on Telegram', tone: 'only-telegram', icon: Cloud };
  }
  if (m.upload === 'uploading') return { text: 'Uploading', tone: 'active', icon: LoaderCircle };
  if (m.upload === 'queued') return { text: 'Queued', tone: 'active', icon: Clock };
  if (m.backup === 'backed_up') return { text: 'Backed up', tone: 'backed-up', icon: CheckCircle };
  if (m.backup === 'partial') {
    const text = m.episodesTotal != null ? `Partial ${m.episodesBacked ?? 0}/${m.episodesTotal}` : 'Partial';
    return { text, tone: 'partial', icon: CircleDashed };
  }
  return { text: 'Not backed up', tone: 'not-backed-up', icon: m.type === 'series' ? CircleOff : CircleSlash };
});

const statusText = computed(() => {
  const m = props.media;
  if (props.telegramView) {
    const count = m.collectionCount || 0;
    return `${badge.value.text}, ${count} ${count === 1 ? 'collection' : 'collections'}`;
  }
  let state = 'Not backed up';
  if (m.backup === 'backed_up') state = 'Backed up';
  else if (m.backup === 'partial') {
    state = m.episodesTotal != null
      ? `Partial, ${m.episodesBacked ?? 0} of ${m.episodesTotal} episodes backed up`
      : 'Partial';
  }
  return m.upload ? `${badge.value.text}, ${state}` : state;
});
</script>

<style scoped>
.media-card {
  position: relative;
  display: flex;
  flex-direction: column;
  overflow: hidden;
  height: 100%;
  border-radius: var(--r-xl);
  color: inherit;
  text-decoration: none;
}

.media-card:has(.media-link:focus-visible) {
  outline: 2px solid var(--primary);
  outline-offset: 3px;
}

.media-link {
  display: block;
  overflow: hidden;
  text-overflow: ellipsis;
  color: inherit;
  text-decoration: none;
}

.media-link:focus-visible {
  outline: none;
}

.media-link::after {
  content: '';
  position: absolute;
  inset: 0;
  z-index: 1;
}

.media-card:hover {
  transform: translateY(-4px) scale(1.02);
  box-shadow: var(--glass-shadow);
}

.media-image-container {
  position: relative;
  width: 100%;
  aspect-ratio: 2 / 3;
  overflow: hidden;
  background: var(--surface-container-highest);
}

.media-image {
  width: 100%;
  height: 100%;
  object-fit: cover;
  transition: transform 0.7s ease;
}

.media-card:hover .media-image {
  transform: scale(1.1);
}

.media-image-fallback {
  width: 100%;
  height: 100%;
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--outline);
}

/* Status badge */
.status-badge {
  position: absolute;
  bottom: 8px;
  left: 8px;
  max-width: calc(100% - 16px);
  white-space: nowrap;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 3px 7px;
  border-radius: var(--r-sm);
  font-family: 'Geist', 'Inter', sans-serif;
  font-size: 12px;
  font-weight: 600;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  backdrop-filter: blur(8px);
}

.status-badge.backed-up {
  background: rgba(34, 197, 94, 0.9);
  color: #05270f;
}

.status-badge.partial {
  background: rgba(250, 204, 21, 0.92);
  color: #2b2100;
}

.status-badge.active {
  background: rgba(96, 165, 250, 0.92);
  color: #04172f;
}

.status-badge.not-backed-up,
.status-badge.only-telegram {
  background: rgba(53, 53, 52, 0.85);
  color: var(--on-surface);
  border: 1px solid var(--outline-variant);
}

.status-badge.in-jellyfin {
  background: rgba(214, 186, 255, 0.92);
  color: #23083f;
}

.status-badge.collections {
  top: 8px;
  bottom: auto;
  left: auto;
  right: 8px;
  background: rgba(14, 14, 14, 0.72);
  color: var(--secondary);
  border: 1px solid var(--outline-variant);
}

.type-chip {
  position: absolute;
  top: 8px;
  left: 8px;
  padding: 3px 7px;
  border-radius: var(--r-sm);
  font-size: 12px;
  background: rgba(14, 14, 14, 0.65);
  color: var(--secondary);
  backdrop-filter: blur(8px);
}

/* Hover overlay */
.media-overlay {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 16px;
  background: rgba(0, 0, 0, 0.45);
  opacity: 0;
  transition: opacity 0.3s ease;
}

.media-card:hover .media-overlay,
.media-card:has(.media-link:focus-visible) .media-overlay {
  opacity: 1;
}

.overlay-btn {
  width: 100%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 6px;
  padding: 8px;
  border-radius: var(--r-lg);
  background: var(--primary);
  color: var(--on-primary);
}

.media-content {
  padding: 14px;
  display: flex;
  flex-direction: column;
  gap: 6px;
  background: var(--glass-bg);
}

.media-title {
  font-size: 1rem;
  font-weight: 600;
  line-height: 1.3;
  margin: 0;
  color: var(--on-surface);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.media-meta {
  display: flex;
  justify-content: space-between;
  align-items: center;
}

.media-year {
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

.media-quality {
  color: var(--tertiary);
  font-size: 12px;
}

.media-copy span {
  white-space: nowrap;
}

.media-copy {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  gap: 2px 8px;
  font-size: 0.8rem;
  color: var(--on-surface-variant);
}

.telegram-link {
  position: relative;
  z-index: 2;
  align-self: flex-start;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 32px;
  padding: 4px 10px;
  margin-top: 2px;
  border-radius: var(--r-lg);
  border: 1px solid var(--outline-variant);
  color: var(--secondary);
  font-size: 12px;
  text-decoration: none;
}

.telegram-link:hover {
  background: var(--surface-container-highest);
  color: var(--on-surface);
}

.telegram-link:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}

@media (max-width: 768px) {
  .media-content {
    padding: 12px 14px;
  }

  .media-title {
    font-size: 0.85rem;
    white-space: normal;
    display: -webkit-box;
    -webkit-line-clamp: 2;
    -webkit-box-orient: vertical;
  }

  .media-overlay {
    display: none;
  }

  .media-link {
    display: inline;
  }

  .telegram-link {
    min-height: 44px;
  }
}
</style>
