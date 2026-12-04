<template>
  <BaseModal :title="title" :describedby="descriptionId" max-width="440px" @close="emit('close')">
    <form :id="formId" class="tmdb-id-form" novalidate @submit.prevent="submit">
      <p :id="descriptionId" class="tmdb-id-text">{{ description }}</p>
      <label :for="inputId" class="tmdb-id-label">TMDB id</label>
      <input
        :id="inputId"
        v-model="value"
        type="text"
        inputmode="numeric"
        autocomplete="off"
        placeholder="e.g. 209867"
        :aria-invalid="error ? 'true' : undefined"
        :aria-describedby="error ? errorId : hintId"
        @keydown.enter.prevent="submit"
      />
      <p v-if="error" :id="errorId" class="tmdb-id-error" role="alert">{{ error }}</p>
      <p v-else :id="hintId" class="tmdb-id-hint">The number in the title's TMDB address, as in themoviedb.org/tv/209867.</p>
      <fieldset
        v-if="askMediaType"
        class="tmdb-id-type"
        :aria-describedby="typeError ? typeErrorId : undefined"
      >
        <legend class="tmdb-id-label">Type</legend>
        <label><input v-model="mediaType" type="radio" value="movie" :name="typeName" /> Movie</label>
        <label><input v-model="mediaType" type="radio" value="tv" :name="typeName" /> Series</label>
      </fieldset>
      <p v-if="typeError" :id="typeErrorId" class="tmdb-id-error" role="alert">{{ typeError }}</p>
    </form>
    <template #footer>
      <button type="button" class="glass-button" @click="emit('close')">Cancel</button>
      <button type="submit" :form="formId" class="glass-button primary" :disabled="busy">{{ submitLabel }}</button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { ref, useId } from 'vue'
import BaseModal from '../BaseModal.vue'

/**
 * Asks for a TMDB id on BaseModal, accepting only a positive whole number. Enter submits. With
 * askMediaType it also asks whether the id is a movie or a series, since TMDB reuses ids across both.
 */
const props = withDefaults(defineProps<{
  title: string
  description: string
  submitLabel?: string
  busy?: boolean
  askMediaType?: boolean
}>(), {
  submitLabel: 'Identify',
  busy: false,
  askMediaType: false,
})

const emit = defineEmits<{
  close: []
  submit: [tmdbId: number, mediaType?: 'movie' | 'tv']
}>()

const value = ref('')
const error = ref<string | null>(null)
const formId = useId()
const inputId = useId()
const descriptionId = useId()
const errorId = useId()
const hintId = useId()
const typeErrorId = useId()
const typeName = useId()
const mediaType = ref<'movie' | 'tv' | null>(null)
const typeError = ref<string | null>(null)

const submit = () => {
  const text = value.value.trim()
  if (!/^\d+$/.test(text) || Number(text) <= 0) {
    error.value = text ? 'The TMDB id must be a positive whole number.' : 'Enter a TMDB id.'
    return
  }
  error.value = null
  if (props.askMediaType && !mediaType.value) {
    typeError.value = 'Choose whether the id is a movie or a series.'
    return
  }
  typeError.value = null
  emit('submit', Number(text), mediaType.value ?? undefined)
}
</script>

<style scoped>
.tmdb-id-form {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

.tmdb-id-text {
  margin: 0 0 0.5rem;
  color: var(--on-surface);
  line-height: 1.5;
}

.tmdb-id-label {
  font-size: 0.85rem;
  font-weight: 600;
  color: var(--on-surface-variant);
}

.tmdb-id-form input {
  min-height: 44px;
  padding: 8px 12px;
  border: 1px solid var(--glass-border);
  border-radius: var(--r-lg);
  background: var(--surface-container-low);
  color: var(--on-surface);
  font: inherit;
}

.tmdb-id-form input[aria-invalid='true'] {
  border-color: var(--error);
}

.tmdb-id-type {
  display: flex;
  flex-wrap: wrap;
  gap: 0.25rem 1rem;
  margin: 0.5rem 0 0;
  padding: 0;
  border: 0;
}

.tmdb-id-type legend {
  width: 100%;
  padding: 0;
  margin-bottom: 0.25rem;
}

.tmdb-id-type label {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  min-height: 44px;
  color: var(--on-surface);
  cursor: pointer;
}

.tmdb-id-hint,
.tmdb-id-error {
  margin: 0;
  font-size: 0.85rem;
}

.tmdb-id-hint {
  color: var(--on-surface-variant);
}

.tmdb-id-error {
  color: var(--error);
}
</style>
