<template>
  <div class="title-about">
    <p v-if="info.tagline" class="tagline">{{ info.tagline }}</p>
    <p v-if="info.overview" class="overview">{{ info.overview }}</p>
    <dl v-if="credits.length" class="credits">
      <template v-for="c in credits" :key="c.label">
        <dt>{{ c.label }}</dt>
        <dd>{{ c.value }}</dd>
      </template>
    </dl>
    <div v-if="info.cast.length" class="cast">
      <h2 class="cast-heading">Cast</h2>
      <ul class="cast-list">
        <li v-for="member in info.cast" :key="member.name + (member.character || '')" class="cast-member">
          <img v-if="member.image_url" :src="member.image_url" alt="" class="cast-photo" loading="lazy" />
          <span v-else class="cast-photo placeholder" aria-hidden="true"><User :size="20" /></span>
          <span class="cast-text">
            <span class="cast-name">{{ member.name }}</span>
            <span v-if="member.character" class="cast-character">{{ member.character }}</span>
          </span>
        </li>
      </ul>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { User } from 'lucide-vue-next'
import type { TitleInfo } from '../../api/titles'

/** Tagline, overview, credits and cast of a title. */
const props = defineProps<{ info: TitleInfo }>()

const credits = computed(() => {
  const i = props.info
  const list: { label: string; value: string }[] = []
  if (i.directors?.length) list.push({ label: i.directors.length === 1 ? 'Director' : 'Directors', value: i.directors.join(', ') })
  if (i.creators?.length) list.push({ label: 'Created by', value: i.creators.join(', ') })
  if (i.studios?.length) list.push({ label: i.studios.length === 1 ? 'Studio' : 'Studios', value: i.studios.join(', ') })
  if (i.networks?.length) list.push({ label: i.networks.length === 1 ? 'Network' : 'Networks', value: i.networks.join(', ') })
  return list
})
</script>

<style scoped>
.title-about {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}
.tagline {
  margin: 0;
  font-style: italic;
  color: #e5e7eb;
}
.overview {
  margin: 0;
  color: #d1d5db;
  line-height: 1.6;
}
.credits {
  display: grid;
  grid-template-columns: max-content 1fr;
  gap: 0.3rem 1rem;
  margin: 0;
  font-size: 0.9rem;
}
.credits dt {
  color: #d1d5db;
  font-weight: 600;
}
.credits dd {
  margin: 0;
  min-width: 0;
}
.cast-heading {
  margin: 0.25rem 0 0.5rem;
  font-size: 1rem;
  font-weight: 700;
}
.cast-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(170px, 1fr));
  gap: 0.6rem;
}
.cast-member {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  min-width: 0;
}
.cast-photo {
  width: 44px;
  height: 44px;
  border-radius: 50%;
  object-fit: cover;
  flex-shrink: 0;
  background: rgba(255, 255, 255, 0.08);
}
.cast-photo.placeholder {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  color: #d1d5db;
}
.cast-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
  font-size: 0.85rem;
}
.cast-name {
  font-weight: 600;
  overflow-wrap: anywhere;
}
.cast-character {
  color: #d1d5db;
  overflow-wrap: anywhere;
}

@media (max-width: 768px) {
  .cast-list {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
  .credits {
    grid-template-columns: 1fr;
  }
  .credits dd {
    margin-bottom: 0.4rem;
  }
}
</style>
