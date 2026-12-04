<template>
  <BaseModal title="Choose Poster from TMDB" @close="emit('close')">
    <div v-if="loading" style="color: #a1a1aa; text-align: center; padding: 2rem;">
      Loading available TMDB posters...
    </div>
    <div v-else-if="posters.length === 0" style="color: #a1a1aa; text-align: center; padding: 1.5rem;">
      No TMDB posters found for this item.
    </div>
    <template v-else>
      <div class="language-tabs" role="tablist">
        <button
          v-for="tab in mainTabs"
          :key="tab.key"
          class="glass-button"
          :class="{ active: activeTab === tab.key }"
          role="tab"
          :aria-selected="activeTab === tab.key"
          :disabled="tab.posters.length === 0"
          @click="activeTab = tab.key"
        >
          {{ tab.label }}
          <span class="tab-count">{{ tab.posters.length }}</span>
        </button>
        <select
          v-if="otherTabs.length"
          aria-label="More languages"
          class="glass-button other-languages"
          :class="{ active: otherTabs.some(tab => tab.key === activeTab) }"
          :value="otherTabs.some(tab => tab.key === activeTab) ? activeTab : ''"
          @change="activeTab = ($event.target as HTMLSelectElement).value"
        >
          <option value="" disabled>More languages ({{ otherTabs.length }})</option>
          <option v-for="tab in otherTabs" :key="tab.key" :value="tab.key">{{ tab.label }} ({{ tab.posters.length }})</option>
        </select>
      </div>
      <div class="posters-grid">
        <button v-for="(path, index) in visiblePosters" :key="path" type="button" @click="select(path)" class="poster-option" :aria-label="`Poster ${index + 1}`" :aria-pressed="currentPoster === path" :style="{ borderColor: currentPoster === path ? 'var(--jellyfin-blue)' : 'transparent' }">
          <img :src="'https://image.tmdb.org/t/p/w185' + path" alt="" loading="lazy" />
          <div v-if="currentPoster === path" style="position: absolute; top: 4px; right: 4px; background: var(--jellyfin-blue); color: white; border-radius: 50%; width: 20px; height: 20px; display: flex; align-items: center; justify-content: center;"><Check :size="12" :stroke-width="3" aria-hidden="true" /></div>
        </button>
      </div>
    </template>

    <div style="border-top: 1px solid rgba(255,255,255,0.08); padding-top: 1rem; display: flex; flex-direction: column; gap: 0.5rem;">
      <label :for="manualUrlInputId" style="font-size: 0.85rem; color: #a1a1aa;">Or enter a poster URL manually:</label>
      <div style="display: flex; gap: 0.5rem; flex-wrap: wrap;">
        <input :id="manualUrlInputId" v-model="manualUrl" type="text" placeholder="https://... o /path.jpg" style="flex-grow: 1; padding: 8px 12px; border-radius: 8px; background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.12); color: #fff;" />
        <button @click="select(manualUrl)" class="glass-button primary">Apply</button>
      </div>
    </div>

    <template #footer>
      <button @click="emit('close')" class="glass-button">Close</button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { ref, computed, onMounted, useId } from 'vue'
import { Check } from 'lucide-vue-next'
import { apiUrl } from '../../config'
import type { TmdbPoster, TmdbPosters } from '../../api/cinegram'
import BaseModal from '../BaseModal.vue'

const props = defineProps<{
  itemPath: string
  currentPoster: string | null
  apply: (path: string) => Promise<boolean>
}>()

const emit = defineEmits<{ close: [] }>()

interface LanguageTab {
  key: string
  label: string
  posters: string[]
}

const NO_LANGUAGE = ''
const PREFERRED = ['es', 'en', NO_LANGUAGE]

const loading = ref(true)
const posters = ref<TmdbPoster[]>([])
const originalLanguage = ref<string | null>(null)
const activeTab = ref(NO_LANGUAGE)
const manualUrlInputId = useId()
const manualUrl = ref(props.currentPoster || '')

const languageNames = new Intl.DisplayNames(['en'], { type: 'language' })

const languageName = (code: string) => {
  if (code === NO_LANGUAGE) return 'No language'
  try {
    return languageNames.of(code) ?? code
  } catch {
    return code
  }
}

/** Spanish, English, no language and the original language first, even when empty; the rest follow by poster count. */
const tabs = computed<LanguageTab[]>(() => {
  const byLanguage = new Map<string, string[]>()
  for (const poster of posters.value) {
    const key = poster.language ?? NO_LANGUAGE
    byLanguage.set(key, [...(byLanguage.get(key) ?? []), poster.file_path])
  }

  const original = originalLanguage.value
  const first = original && !PREFERRED.includes(original) ? [...PREFERRED, original] : PREFERRED
  const rest = [...byLanguage.keys()]
    .filter(key => !first.includes(key))
    .sort((a, b) => byLanguage.get(b)!.length - byLanguage.get(a)!.length || languageName(a).localeCompare(languageName(b)))

  return [...first, ...rest].map(key => ({
    key,
    label: key === original ? `${languageName(key)} (original)` : languageName(key),
    posters: byLanguage.get(key) ?? []
  }))
})

const mainTabCount = computed(() =>
  originalLanguage.value && !PREFERRED.includes(originalLanguage.value) ? PREFERRED.length + 1 : PREFERRED.length)
const mainTabs = computed(() => tabs.value.slice(0, mainTabCount.value))
const otherTabs = computed(() => tabs.value.slice(mainTabCount.value))

const visiblePosters = computed(() => tabs.value.find(tab => tab.key === activeTab.value)?.posters ?? [])

const select = async (path: string) => {
  if (!path.trim()) return
  if (await props.apply(path.trim())) emit('close')
}

onMounted(async () => {
  try {
    const res = await fetch(`${apiUrl}${props.itemPath}/posters`)
    if (res.ok) {
      const found: TmdbPosters = await res.json()
      posters.value = found.posters
      originalLanguage.value = found.original_language
      const current = tabs.value.find(tab => props.currentPoster && tab.posters.includes(props.currentPoster))
      activeTab.value = (current ?? tabs.value.find(tab => tab.posters.length > 0))?.key ?? NO_LANGUAGE
    }
  } catch (err) {
    console.error(err)
  } finally {
    loading.value = false
  }
})
</script>

<style scoped>
.posters-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(110px, 1fr));
  grid-auto-rows: max-content;
  gap: 0.75rem;
  flex: 1 1 auto;
  min-height: 0;
  overflow-y: auto;
  padding-right: 0.5rem;
}

.poster-option {
  position: relative;
  padding: 0;
  background: none;
  color: inherit;
  font: inherit;
  cursor: pointer;
  border-radius: 8px;
  overflow: hidden;
  border: 3px solid transparent;
  transition: all 0.2s;
}

.poster-option img {
  display: block;
  width: 100%;
  aspect-ratio: 2 / 3;
  object-fit: cover;
  background: rgba(255, 255, 255, 0.05);
}

.poster-option:hover {
  transform: scale(1.05);
  box-shadow: 0 4px 12px rgba(0,0,0,0.5);
}

.language-tabs {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  flex-shrink: 0;
}

@media (max-width: 600px) {
  .language-tabs {
    flex-wrap: nowrap;
    overflow-x: auto;
    scrollbar-width: none;
    margin-right: -1.5rem;
    padding-right: 1.5rem;
  }

  .language-tabs > * {
    flex-shrink: 0;
  }
}

.language-tabs .glass-button {
  padding: 6px 12px;
  font-size: 0.85rem;
  white-space: nowrap;
}

.other-languages option {
  background: #18181b;
  color: #fff;
}

.language-tabs .glass-button:disabled {
  opacity: 0.4;
  cursor: default;
}

.tab-count {
  margin-left: 6px;
  opacity: 0.7;
  font-size: 0.8em;
}
</style>
