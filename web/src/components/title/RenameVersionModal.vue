<template>
  <BaseModal title="Rename version" :subtitle="`${seasonName}: ${version.label}`" max-width="460px" @close="emit('close')">
    <form :id="formId" @submit.prevent="save">
      <label :for="inputId" class="field-label">Name</label>
      <input :id="inputId" v-model="name" type="text" class="field-input" :placeholder="version.manual ? 'Automatic' : version.label" />
      <p class="field-help">
        Written as the notes of its {{ version.collections.length }} {{ version.collections.length === 1 ? 'collection' : 'collections' }},
        which also become the version suffix of the downloaded files. Leave it empty to go back to automatic grouping.
      </p>
    </form>
    <template #footer>
      <button type="button" class="glass-button" @click="emit('close')">Cancel</button>
      <button type="submit" :form="formId" class="glass-button primary" :disabled="saving">
        {{ saving ? 'Saving…' : name.trim() ? 'Rename' : 'Back to automatic' }}
      </button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { ref, useId } from 'vue'
import BaseModal from '../BaseModal.vue'
import { renameVersion, type SeriesVersion } from '../../api/versions'
import { useNotifications } from '../../composables/useNotifications'

/** Names a series version by hand, or clears the name so the version is grouped automatically again. */
const props = defineProps<{
  seriesId: number
  season: number
  seasonName: string
  version: SeriesVersion
}>()
const emit = defineEmits<{ close: []; renamed: [] }>()

const notify = useNotifications()
const formId = useId()
const inputId = useId()
const name = ref(props.version.manual ? props.version.label : '')
const saving = ref(false)

const save = async () => {
  saving.value = true
  try {
    await renameVersion(props.seriesId, props.season, props.version.key, name.value.trim())
    notify.success(name.value.trim() ? `Version renamed to ${name.value.trim()}.` : 'Version back to automatic grouping.')
    emit('renamed')
  } catch (err) {
    console.error(err)
    notify.error('Error renaming the version.')
  } finally {
    saving.value = false
  }
}
</script>

<style scoped src="./version-form.css"></style>
