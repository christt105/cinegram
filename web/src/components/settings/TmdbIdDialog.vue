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

/** Asks for a TMDB id on BaseModal, accepting only a positive whole number. Enter submits. */
withDefaults(defineProps<{
  title: string
  description: string
  submitLabel?: string
  busy?: boolean
}>(), {
  submitLabel: 'Identify',
  busy: false,
})

const emit = defineEmits<{
  close: []
  submit: [tmdbId: number]
}>()

const value = ref('')
const error = ref<string | null>(null)
const formId = useId()
const inputId = useId()
const descriptionId = useId()
const errorId = useId()
const hintId = useId()

const submit = () => {
  const text = value.value.trim()
  if (!/^\d+$/.test(text) || Number(text) <= 0) {
    error.value = text ? 'The TMDB id must be a positive whole number.' : 'Enter a TMDB id.'
    return
  }
  error.value = null
  emit('submit', Number(text))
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
