<template>
  <BaseModal title="Move to version" :subtitle="`${context}: ${collection.name || currentLabel}`" max-width="500px" @close="emit('close')">
    <form :id="formId" @submit.prevent="save">
      <fieldset class="targets">
        <legend class="field-label">Move this collection out of {{ currentLabel }} into</legend>
        <label v-for="v in targets" :key="v.key" class="target" :class="{ disabled: !v.manual }">
          <input v-model="choice" type="radio" :name="formId" :value="v.key" :disabled="!v.manual" />
          <span class="target-text">
            <span class="target-name">{{ v.label }}</span>
            <span class="target-facts">{{ v.manual ? 'Named version' : 'Automatic version: rename it first to move collections into it' }}</span>
          </span>
        </label>
        <label class="target">
          <input v-model="choice" type="radio" :name="formId" :value="NEW" />
          <span class="target-text"><span class="target-name">A new version</span></span>
        </label>
        <input
          v-if="choice === NEW"
          v-model="newName"
          type="text"
          class="field-input new-name"
          aria-label="Name of the new version"
          placeholder="e.g. Erai BDRip"
        />
        <label v-if="collection.notes" class="target">
          <input v-model="choice" type="radio" :name="formId" :value="AUTOMATIC" />
          <span class="target-text">
            <span class="target-name">Back to automatic grouping</span>
            <span class="target-facts">Clears the name, so its quality, codec and languages decide</span>
          </span>
        </label>
      </fieldset>
      <p class="field-help">The version name is stored as the collection's notes, which also become the version suffix of the downloaded file.</p>
    </form>
    <template #footer>
      <button type="button" class="glass-button" @click="emit('close')">Cancel</button>
      <button type="submit" :form="formId" class="glass-button primary" :disabled="saving || !target">
        {{ saving ? 'Moving…' : 'Move' }}
      </button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { computed, ref, useId } from 'vue'
import BaseModal from '../BaseModal.vue'
import type { TelegramCollection } from '../../api/cinegram'
import { moveCollectionToVersion, type SeriesVersion } from '../../api/versions'
import { useNotifications } from '../../composables/useNotifications'

/** Moves one collection of a season into a named version, a new one, or back to automatic grouping. */
const props = defineProps<{
  collection: TelegramCollection
  context: string
  versions: SeriesVersion[]
}>()
const emit = defineEmits<{ close: []; moved: [] }>()

const NEW = '__new__'
const AUTOMATIC = '__automatic__'

const notify = useNotifications()
const formId = useId()
const choice = ref<string>(NEW)
const newName = ref('')
const saving = ref(false)

const current = computed(() => props.versions.find(v => v.collections.some(c => c.id === props.collection.id)) ?? null)
const currentLabel = computed(() => current.value?.label ?? 'its version')
const targets = computed(() => props.versions.filter(v => v.kind === 'episodes' && v !== current.value))

const target = computed((): { label: string | null } | null => {
  if (choice.value === AUTOMATIC) return { label: null }
  if (choice.value === NEW) return newName.value.trim() ? { label: newName.value.trim() } : null
  const v = targets.value.find(t => t.key === choice.value)
  return v ? { label: v.label } : null
})

const save = async () => {
  const t = target.value
  if (!t) return
  saving.value = true
  try {
    await moveCollectionToVersion(props.collection.id, t.label)
    notify.success(t.label ? `Moved to ${t.label}.` : 'Back to automatic grouping.')
    emit('moved')
  } catch (err) {
    console.error(err)
    notify.error('Error moving the collection.')
  } finally {
    saving.value = false
  }
}
</script>

<style scoped src="./version-form.css"></style>
<style scoped>
.targets {
  display: flex;
  flex-direction: column;
  gap: 6px;
  margin: 0;
  padding: 0;
  border: none;
}
.target {
  display: flex;
  align-items: center;
  gap: 10px;
  min-height: 44px;
  padding: 6px 12px;
  border: 1px solid var(--glass-border);
  border-radius: var(--r-lg);
  cursor: pointer;
}
.target:has(input:checked) {
  border-color: var(--jellyfin-blue);
  background: rgba(0, 164, 220, 0.08);
}
.target.disabled {
  cursor: not-allowed;
}
.target input {
  accent-color: var(--jellyfin-blue);
}
.target-text {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.target-name {
  font-weight: 600;
}
.target-facts {
  font-size: 0.8rem;
  color: var(--on-surface-variant);
}
.new-name {
  margin-bottom: 4px;
}
</style>
