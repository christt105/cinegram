<template>
  <BaseModal :title="title" :subtitle="seriesTitle" max-width="560px" @close="emit('close')">
    <p v-if="loadError" class="season-note" role="alert">{{ loadError }}</p>
    <template v-else-if="seasonVersions">
      <fieldset v-if="season != null && single && single.versions.length > 1" class="version-picker">
        <legend>Version</legend>
        <label v-for="v in single.versions" :key="v.key" class="version-option">
          <input v-model="choices[single.season]" type="radio" :name="`version-${uid}`" :value="v.key" />
          <span class="version-name">{{ v.label }}</span>
          <span class="version-facts">{{ versionFacts(v) }}</span>
        </label>
      </fieldset>

      <div v-else-if="season == null && seasonVersions.length" class="season-pickers">
        <div v-for="s in seasonVersions" :key="s.season" class="season-picker">
          <template v-if="s.versions.length > 1">
            <label :for="`${uid}-season-${s.season}`">{{ seasonName(s.season) }}</label>
            <select :id="`${uid}-season-${s.season}`" v-model="choices[s.season]">
              <option v-for="v in s.versions" :key="v.key" :value="v.key">{{ v.label }} ({{ versionFacts(v) }})</option>
            </select>
          </template>
          <template v-else>
            <span>{{ seasonName(s.season) }}</span>
            <span class="only-version">{{ s.versions.length ? `${s.versions[0]!.label} (${versionFacts(s.versions[0]!)})` : 'Nothing on Telegram' }}</span>
          </template>
        </div>
      </div>

      <div v-if="gapSeasons.length" class="gaps" aria-live="polite">
        <p v-for="g in gapSeasons" :key="g.season" class="gap-line">
          <template v-if="season == null">{{ seasonName(g.season) }}: </template>{{ g.label }} lacks {{ g.episodes.map(episodeCode).join(', ') }}<template v-if="fillGaps && g.sources">: fill them from {{ g.sources }}</template><template v-else-if="!fillGaps">: skipped</template>
        </p>
        <label class="gap-toggle">
          <input v-model="fillGaps" type="checkbox" />
          Fill missing episodes from another version
        </label>
      </div>

      <p v-if="!plan" class="season-note" role="status">Working out what to queue...</p>
      <dl v-else class="season-facts" aria-live="polite">
        <div>
          <dt>Already on disk</dt>
          <dd>{{ plan.already_on_disk_count }}<template v-if="plan.already_on_disk_count"> (left out)</template></dd>
        </div>
        <div>
          <dt>Already queued</dt>
          <dd>{{ plan.already_queued_count }}<template v-if="plan.already_queued_count"> (left out)</template></dd>
        </div>
        <div>
          <dt>Duplicates skipped</dt>
          <dd>{{ duplicatesSkipped }}</dd>
        </div>
        <div class="season-total">
          <dt>To queue</dt>
          <dd>{{ countLabel(plan.collection_count) }} ({{ formatBytes(plan.size_bytes) }})</dd>
        </div>
      </dl>
      <p v-if="plan && plan.collection_count === 0" class="season-note">
        Nothing to queue: every collection {{ season != null ? 'of this version' : 'of these versions' }} is already on disk or queued.
      </p>
    </template>
    <p v-else class="season-note" role="status">Loading versions...</p>

    <template #footer>
      <button type="button" class="glass-button" @click="emit('close')">Cancel</button>
      <button type="button" class="glass-button primary" :disabled="loading || !plan || plan.collection_count === 0" @click="enqueue">
        {{ loading ? 'Queueing…' : `Queue ${countLabel(plan?.collection_count ?? 0)}` }}
      </button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { computed, onMounted, reactive, ref, useId, watch } from 'vue'
import BaseModal from '../BaseModal.vue'
import {
  enqueueVersions, fetchDownloadPlan, fetchSeriesVersions,
  type SeasonVersions, type SeriesDownloadPlan, type SeriesVersion
} from '../../api/versions'
import { formatBytes } from '../../utils/format'
import { useDownloadActivity } from '../../composables/useDownloadActivity'
import { useNotifications, viewInTransfers } from '../../composables/useNotifications'
import { useSystemStatus } from '../../composables/useSystemStatus'

/**
 * Asks which version to download, of one season or of every season of a series, and shows the
 * server's plan for it before queueing: what it queues and how big, what is already on disk or
 * queued, duplicates left out, and the episodes the version lacks, filled from another one or skipped.
 */
const props = defineProps<{
  seriesId: number | string
  seriesTitle?: string | null
  /** The season to download; the whole series when left out. */
  season?: number
  /** The series' versions per season, when the page already has them. */
  versions?: SeasonVersions[] | null
  /** The version key chosen for each season number; the first version otherwise. */
  initialChoices?: Record<number, string>
}>()
const emit = defineEmits<{ close: [] }>()

const uid = useId()
const notify = useNotifications()
const { refresh: refreshStatus } = useSystemStatus()
const activity = useDownloadActivity()
const loading = ref(false)
const loadError = ref<string | null>(null)

const title = computed(() => props.season != null ? `Download ${seasonName(props.season)}` : 'Download Series')

const seasonVersions = ref<SeasonVersions[] | null>(null)
const single = computed(() => seasonVersions.value?.find(s => s.season === props.season) ?? null)
const choices = reactive<Record<number, string>>({})
const fillGaps = ref(true)
const plans = ref<{ fill: SeriesDownloadPlan; skip: SeriesDownloadPlan } | null>(null)
const plan = computed(() => plans.value ? (fillGaps.value ? plans.value.fill : plans.value.skip) : null)

const seasonName = (n: number) => n === 0 ? 'Specials' : `Season ${n}`
const pad = (n: number) => String(n).padStart(2, '0')
const episodeCode = (n: number) => `E${pad(n)}`
const countLabel = (n: number) => `${n} ${n === 1 ? 'collection' : 'collections'}`
const versionFacts = (v: SeriesVersion) => {
  const count = v.kind === 'pack' ? 'season pack' : `${v.episodes.length} ${v.episodes.length === 1 ? 'episode' : 'episodes'}`
  return `${count}, ${formatBytes(v.size_bytes)}`
}

const duplicatesSkipped = computed(() => plan.value?.seasons.reduce((n, s) => n + s.duplicates_skipped, 0) ?? 0)

const gapSeasons = computed(() => {
  if (!plans.value) return []
  return plans.value.fill.seasons
    .map(filled => {
      const skipped = plans.value!.skip.seasons.find(s => s.season === filled.season)
      const episodes = [...new Set([...filled.filled_gaps.map(g => g.episode), ...(skipped?.skipped_gaps ?? [])])].sort((a, b) => a - b)
      const sources = [...new Set(filled.filled_gaps.map(g => g.version_label))].join(', ')
      return { season: filled.season, label: filled.version_label ?? 'This version', episodes, sources }
    })
    .filter(g => g.episodes.length > 0)
})

const chosen = () => {
  const result: Record<number, string> = {}
  for (const s of seasonVersions.value ?? []) {
    if (props.season != null && s.season !== props.season) continue
    const key = choices[s.season]
    if (key) result[s.season] = key
  }
  return result
}

let request = 0
const loadPlans = async () => {
  if (!seasonVersions.value) return
  const id = ++request
  const selection = chosen()
  try {
    const [fill, skip] = await Promise.all([
      fetchDownloadPlan(props.seriesId, selection, true, props.season),
      fetchDownloadPlan(props.seriesId, selection, false, props.season),
    ])
    if (id === request) plans.value = { fill, skip }
  } catch (err) {
    console.error(err)
    if (id === request) loadError.value = 'Could not work out what to download. Try again later.'
  }
}

watch(choices, loadPlans, { deep: true })

onMounted(async () => {
  activity?.refresh()
  try {
    seasonVersions.value = props.versions ?? await fetchSeriesVersions(props.seriesId)
  } catch (err) {
    console.error(err)
    loadError.value = 'Could not load the versions of this series.'
    return
  }
  for (const s of seasonVersions.value) {
    const wanted = props.initialChoices?.[s.season]
    const key = s.versions.some(v => v.key === wanted) ? wanted : s.versions[0]?.key
    if (key) choices[s.season] = key
  }
  loadPlans()
})

const enqueue = async () => {
  loading.value = true
  try {
    const result = await enqueueVersions(props.seriesId, chosen(), fillGaps.value, props.season)
    const message = result.message ?? 'Download queued.'
    if (result.status === 'ok') notify.success(message, viewInTransfers)
    else notify.info(message, viewInTransfers)
    refreshStatus()
    activity?.refresh()
    emit('close')
  } catch (err) {
    console.error(err)
    notify.error(props.season != null ? 'Error downloading season.' : 'Error downloading series.')
  } finally {
    loading.value = false
  }
}
</script>

<style scoped>
.version-picker {
  display: flex;
  flex-direction: column;
  gap: 6px;
  margin: 0 0 16px;
  padding: 0;
  border: none;
}

.version-picker legend {
  margin-bottom: 6px;
  color: var(--on-surface-variant);
}

.version-option {
  display: grid;
  grid-template-columns: auto 1fr;
  column-gap: 10px;
  align-items: center;
  min-height: 44px;
  padding: 8px 12px;
  border: 1px solid var(--glass-border);
  border-radius: var(--r-lg);
  cursor: pointer;
}

.version-option:has(input:checked) {
  border-color: var(--jellyfin-blue);
  background: rgba(0, 164, 220, 0.08);
}

.version-option input {
  grid-row: span 2;
  accent-color: var(--jellyfin-blue);
}

.version-name {
  font-weight: 600;
}

.version-facts,
.only-version {
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}

.season-pickers {
  display: flex;
  flex-direction: column;
  gap: 10px;
  margin-bottom: 16px;
}

.season-picker {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
}

.season-picker select {
  flex: 1 1 220px;
  max-width: 100%;
  min-height: 40px;
  padding: 6px 10px;
  border-radius: 8px;
  background: var(--surface-container);
  border: 1px solid rgba(255, 255, 255, 0.12);
  color: inherit;
}

.gaps {
  margin-bottom: 16px;
  padding: 10px 12px;
  border-radius: var(--r-lg);
  background: rgba(245, 191, 0, 0.08);
  border: 1px solid rgba(245, 191, 0, 0.25);
}

.gap-line {
  margin: 0 0 6px;
}

.gap-toggle {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  min-height: 36px;
  cursor: pointer;
}

.gap-toggle input {
  width: 16px;
  height: 16px;
  accent-color: var(--jellyfin-blue);
}

.season-facts {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin: 0;
}

.season-facts div {
  display: flex;
  justify-content: space-between;
  gap: 16px;
}

.season-facts dt {
  color: var(--on-surface-variant);
}

.season-facts dd {
  margin: 0;
  font-weight: 600;
  text-align: right;
  font-variant-numeric: tabular-nums;
}

.season-total {
  padding-top: 8px;
  border-top: 1px solid var(--glass-border);
}

.season-note {
  margin: 12px 0 0;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}
</style>
