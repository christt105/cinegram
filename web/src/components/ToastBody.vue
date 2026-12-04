<template>
  <div class="toast-body">
    <p class="toast-message">{{ toast.message }}</p>
    <router-link v-if="toast.action" :to="toast.action.to" class="toast-action" @click="emit('dismiss')">
      {{ toast.action.label }}
    </router-link>
  </div>
  <button type="button" class="toast-dismiss" aria-label="Dismiss notification" title="Dismiss" @click="emit('dismiss')">
    <X :size="16" aria-hidden="true" />
  </button>
</template>

<script setup lang="ts">
import { X } from 'lucide-vue-next'
import type { DeepReadonly } from 'vue'
import type { Toast } from '../composables/useNotifications'

/** The message, optional action link and dismiss button of one toast. */
defineProps<{ toast: DeepReadonly<Toast> }>()
const emit = defineEmits<{ dismiss: [] }>()
</script>

<style scoped>
.toast-body {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.toast-message {
  margin: 0;
  font-size: 0.9rem;
  line-height: 1.4;
  white-space: pre-line;
  overflow-wrap: anywhere;
}

.toast-action {
  align-self: flex-start;
  color: var(--primary);
  font-size: 0.85rem;
  font-weight: 600;
  text-decoration: underline;
  text-underline-offset: 2px;
}

.toast-dismiss {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 28px;
  height: 28px;
  border: none;
  border-radius: var(--r-lg);
  background: transparent;
  color: var(--on-surface-variant);
  cursor: pointer;
}

.toast-dismiss:hover,
.toast-dismiss:focus-visible {
  background: rgba(255, 255, 255, 0.08);
  color: var(--on-surface);
}
</style>
