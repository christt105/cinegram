<template>
  <header class="title-header glass-panel" :class="{ compact }">
    <div v-if="backdrop" class="title-backdrop" :style="{ backgroundImage: `url(${backdrop})` }" aria-hidden="true"></div>
    <img v-if="poster" :src="poster" alt="" class="title-poster" />
    <div class="title-main">
      <h1 class="title-name">{{ info.title || 'Unknown Title' }}</h1>
      <p v-if="info.original_title" class="original-title"><span class="sr-only">Original title: </span>{{ info.original_title }}</p>
      <p class="title-meta">
        <span v-if="info.year">{{ info.year }}</span>
        <span v-if="runtime">{{ runtime }}</span>
        <span v-if="info.certification" class="cert"><span class="sr-only">Rated </span>{{ info.certification }}</span>
        <span v-if="seasonsLabel">{{ seasonsLabel }}</span>
        <span v-if="info.rating" class="rating">
          <Star :size="14" aria-hidden="true" />
          <span class="sr-only">Rating </span>{{ info.rating.toFixed(1) }}<span v-if="info.vote_count" class="votes">({{ votes }} votes)</span>
        </span>
      </p>
      <p v-if="info.genres.length" class="genres">{{ info.genres.join(', ') }}</p>

      <ul class="status-line" aria-label="Status">
        <li v-for="s in status" :key="s.text" class="status-chip" :class="s.tone">
          <component :is="s.icon" :size="13" aria-hidden="true" /> {{ s.text }}
        </li>
      </ul>

      <div class="title-tools">
        <slot name="actions" />
        <ActionMenu v-if="adminItems.length" :label="`More actions for ${info.title || 'this title'}`" text="More" :items="adminItems" />
        <a :href="tmdbUrl" target="_blank" rel="noopener noreferrer" class="glass-button tmdb-link">
          TMDB {{ info.tmdb_id }}<span class="sr-only"> (opens in a new tab)</span>
        </a>
      </div>

      <slot />
    </div>
  </header>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { Star } from 'lucide-vue-next'
import type { TitleInfo } from '../../api/titles'
import { formatDuration } from '../../utils/versions'
import ActionMenu from '../menu/ActionMenu.vue'
import type { MenuItem } from '../menu/menuItem'
import type { TitleStatus } from './TitleStatus'

/** The top of the title page: backdrop, poster, title, facts, status line, title-wide actions and the admin "More" menu. */
const props = defineProps<{
  info: TitleInfo
  poster: string | null
  status: TitleStatus[]
  adminItems: MenuItem[]
  /** Small poster beside the title for phones; the default slot then usually stays empty. */
  compact?: boolean
}>()

const backdrop = computed(() => props.info.backdrop_url || props.poster)
const runtime = computed(() => {
  const minutes = props.info.runtime_minutes
  if (!minutes) return null
  const text = formatDuration(minutes * 60)
  return props.info.media_type === 'tv' ? `${text} per episode` : text
})
const seasonsLabel = computed(() => {
  const { seasons, episodes } = props.info
  if (props.info.media_type !== 'tv' || !seasons) return null
  const s = `${seasons} ${seasons === 1 ? 'season' : 'seasons'}`
  return episodes ? `${s}, ${episodes} episodes` : s
})
const votes = computed(() => props.info.vote_count?.toLocaleString('en-US'))
const tmdbUrl = computed(() => `https://www.themoviedb.org/${props.info.media_type}/${props.info.tmdb_id}`)
</script>

<style scoped src="../item-detail/buttons.css"></style>
<style scoped>
.title-header {
  position: relative;
  display: flex;
  gap: 2rem;
  padding: 1.75rem;
  border-radius: var(--r-2xl);
  overflow: hidden;
  margin-bottom: 2rem;
}
.title-backdrop {
  position: absolute;
  inset: 0;
  background-size: cover;
  background-position: center top;
  filter: blur(20px) brightness(0.35);
  transform: scale(1.1);
  z-index: 0;
}
.title-poster,
.title-main {
  position: relative;
  z-index: 1;
}
.title-poster {
  width: 220px;
  flex-shrink: 0;
  align-self: flex-start;
  border-radius: var(--r-xl);
  box-shadow: 0 20px 40px rgba(0, 0, 0, 0.6);
  border: 1px solid var(--glass-border);
}
.title-main {
  display: flex;
  flex-direction: column;
  gap: 0.6rem;
  min-width: 0;
  flex: 1 1 auto;
}
.title-name {
  margin: 0;
  font-size: 2.2rem;
  font-weight: 700;
  line-height: 1.15;
}
.original-title {
  margin: 0;
  color: #d1d5db;
  font-style: italic;
}
.title-meta {
  margin: 0;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.35rem 1rem;
  color: #e5e7eb;
  font-weight: 600;
}
.cert {
  padding: 1px 7px;
  border: 1px solid rgba(255, 255, 255, 0.45);
  border-radius: 4px;
  font-size: 0.85rem;
}
.rating {
  display: inline-flex;
  align-items: center;
  gap: 0.3rem;
  color: #fcd34d;
}
.votes {
  margin-left: 0.3rem;
  color: #d1d5db;
  font-weight: 400;
  font-size: 0.85rem;
}
.genres {
  margin: 0;
  color: #d1d5db;
}
.status-line {
  list-style: none;
  margin: 0.25rem 0 0;
  padding: 0;
  display: flex;
  flex-wrap: wrap;
  gap: 0.45rem;
}
.status-chip {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  padding: 3px 10px;
  border-radius: var(--r-full);
  font-size: 0.8rem;
  font-weight: 600;
  background: rgba(0, 0, 0, 0.35);
  border: 1px solid rgba(255, 255, 255, 0.18);
  color: #e5e7eb;
}
.status-chip.good { border-color: rgba(74, 222, 128, 0.45); color: #86efac; }
.status-chip.partial { border-color: rgba(245, 191, 0, 0.5); color: #fcd34d; }
.status-chip.active { border-color: rgba(214, 186, 255, 0.5); color: #e9d5ff; }
.status-chip.info { border-color: rgba(96, 165, 250, 0.5); color: #bfdbfe; }
.title-tools {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  align-items: center;
  margin-top: 0.25rem;
}
.tmdb-link {
  text-decoration: none;
  color: #a5f3fc;
}

@media (max-width: 768px) {
  .title-header {
    gap: 1rem;
    padding: 1rem;
    margin-bottom: 1.25rem;
  }
  .title-poster {
    width: 84px;
    border-radius: var(--r-lg);
  }
  .title-name {
    font-size: 1.35rem;
  }
  .title-main {
    gap: 0.4rem;
  }
  .title-meta {
    gap: 0.2rem 0.75rem;
    font-size: 0.85rem;
  }
  .genres,
  .original-title {
    font-size: 0.85rem;
  }
  .status-chip {
    font-size: 0.75rem;
    padding: 2px 8px;
  }
}
</style>
