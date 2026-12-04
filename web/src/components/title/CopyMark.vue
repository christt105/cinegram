<template>
  <span v-if="check" class="copy-mark" :class="state.tone">
    <component :is="state.icon" :size="12" aria-hidden="true" />
    {{ state.text }}
  </span>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { CheckCircle, CircleDashed, CircleSlash } from 'lucide-vue-next'
import { PAIRED_MATCHES, type UploadedFileCheck } from '../../api/titles'

/**
 * Whether a Jellyfin file has a copy on Telegram: paired with a collection by path, name or size in the same episode,
 * likely (the same size elsewhere in the title) or none.
 */
const props = defineProps<{ check: UploadedFileCheck | null | undefined }>()

const state = computed(() => {
  const match = props.check?.match
  if (props.check?.uploaded || (match && PAIRED_MATCHES.includes(match))) return { text: 'On Telegram', tone: 'copied', icon: CheckCircle }
  if (props.check?.size_match) return { text: 'Likely on Telegram (same size)', tone: 'likely', icon: CircleDashed }
  return { text: 'No copy', tone: 'none', icon: CircleSlash }
})
</script>

<style scoped>
.copy-mark {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 8px;
  border-radius: var(--r-full);
  font-size: 0.75rem;
  font-weight: 600;
  width: fit-content;
}
.copy-mark.copied {
  background: rgba(34, 197, 94, 0.14);
  color: #7ee2a8;
}
.copy-mark.likely {
  background: rgba(245, 191, 0, 0.14);
  color: var(--warning);
}
.copy-mark.none {
  background: rgba(255, 255, 255, 0.06);
  color: var(--on-surface-variant);
}
</style>
