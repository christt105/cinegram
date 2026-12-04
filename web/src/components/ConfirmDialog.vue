<template>
  <BaseModal :title="title" role="alertdialog" :describedby="messageId" max-width="440px" @close="emit('settle', false)">
    <p :id="messageId" class="confirm-message">{{ message }}</p>
    <template #footer>
      <button ref="cancelButton" type="button" class="glass-button" @click="emit('settle', false)">{{ cancelLabel }}</button>
      <button ref="confirmButton" type="button" class="glass-button" :class="danger ? 'confirm-danger' : 'primary'" @click="emit('settle', true)">
        {{ confirmLabel }}
      </button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { onMounted, ref, useId } from 'vue'
import BaseModal from './BaseModal.vue'

/** A yes/no question on BaseModal. A dangerous one gets a red confirm button and starts on Cancel. */
const props = withDefaults(defineProps<{
  title: string
  message: string
  confirmLabel?: string
  cancelLabel?: string
  danger?: boolean
}>(), {
  confirmLabel: 'Confirm',
  cancelLabel: 'Cancel',
  danger: false
})

const emit = defineEmits<{ settle: [confirmed: boolean] }>()

const messageId = useId()
const cancelButton = ref<HTMLButtonElement | null>(null)
const confirmButton = ref<HTMLButtonElement | null>(null)

onMounted(() => {
  (props.danger ? cancelButton : confirmButton).value?.focus()
})
</script>

<style scoped>
.confirm-message {
  margin: 0;
  color: var(--on-surface);
  line-height: 1.5;
  white-space: pre-line;
  overflow-wrap: anywhere;
}

.confirm-danger {
  background: rgba(255, 180, 171, 0.15);
  border-color: rgba(255, 180, 171, 0.45);
  color: var(--error);
}

.confirm-danger:hover {
  background: rgba(255, 180, 171, 0.3);
  border-color: rgba(255, 180, 171, 0.6);
  color: var(--error);
}
</style>
