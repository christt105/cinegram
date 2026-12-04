<template>
  <section class="also-found glass-panel" :aria-labelledby="headingId">
    <h2 :id="headingId">{{ heading }}</h2>
    <div class="also-groups">
      <div v-for="group in groups" :key="group.tab" class="also-group">
        <h3>{{ group.label }} <span class="also-total">{{ group.total }}</span></h3>
        <ul>
          <li v-for="match in group.matches" :key="match.key">
            <router-link :to="match.to" class="also-link">
              {{ match.title }}<span v-if="match.year" class="also-meta"> ({{ match.year }})</span>
              <span v-if="match.kind" class="also-meta also-kind">{{ match.kind }}</span>
            </router-link>
          </li>
        </ul>
        <router-link :to="group.to" class="also-all">
          See all {{ group.total }} in {{ group.label }}
          <ArrowRight :size="14" aria-hidden="true" />
        </router-link>
      </div>
    </div>
  </section>
</template>

<script setup lang="ts">
import { useId } from 'vue'
import { ArrowRight } from 'lucide-vue-next'
import type { CrossTabGroup } from '../../composables/useCrossTabMatches'

/** Titles matching the search in the other catalogue tabs, as direct links and a link to each tab. */
defineProps<{
  groups: CrossTabGroup[]
  heading: string
}>()

const headingId = useId()
</script>

<style scoped>
.also-found {
  display: flex;
  flex-direction: column;
  gap: var(--sp-sm);
  margin-top: var(--sp-md);
  padding: 16px 20px;
}

.also-found h2 {
  margin: 0;
  font-size: 1rem;
  font-weight: 600;
}

.also-groups {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
  gap: var(--sp-md);
}

.also-group {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 0;
}

.also-group h3 {
  margin: 0;
  font-size: 0.85rem;
  font-weight: 600;
  color: var(--on-surface-variant);
}

.also-total {
  margin-left: 4px;
  font-weight: 400;
}

.also-group ul {
  margin: 0;
  padding: 0;
  list-style: none;
  display: flex;
  flex-direction: column;
}

.also-link {
  display: block;
  padding: 6px 0;
  min-height: 24px;
  color: var(--on-surface);
  text-decoration: none;
  overflow-wrap: anywhere;
}

.also-link:hover {
  color: var(--primary);
  text-decoration: underline;
}

.also-meta {
  color: var(--on-surface-variant);
  font-size: 0.85em;
}

.also-kind {
  margin-left: 6px;
}

.also-all {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  align-self: flex-start;
  padding: 6px 0;
  color: var(--primary);
  font-size: 0.85rem;
  font-weight: 600;
  text-decoration: none;
}

.also-all:hover {
  text-decoration: underline;
}
</style>
