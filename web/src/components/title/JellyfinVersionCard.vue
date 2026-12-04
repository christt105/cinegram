<template>
  <VersionCard :version="version">
    <template #badges>
      <CopyMark :check="check" />
    </template>
    <template #actions>
      <button type="button" class="glass-button primary" :aria-label="`Upload version ${version.name} to Telegram`" @click="emit('upload')">
        <UploadCloud :size="16" aria-hidden="true" /> Upload
      </button>
    </template>
  </VersionCard>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { UploadCloud } from 'lucide-vue-next'
import type { UploadedFileCheck } from '../../api/titles'
import { versionFromJellyfin } from '../../utils/versions'
import VersionCard from './VersionCard.vue'
import CopyMark from './CopyMark.vue'

/** A Jellyfin media source of a movie as a version card, with its Telegram copy mark and Upload. */
const props = defineProps<{
  source: any
  check: UploadedFileCheck | null | undefined
}>()

const emit = defineEmits<{ upload: [] }>()

const version = computed(() => versionFromJellyfin(props.source))
</script>
