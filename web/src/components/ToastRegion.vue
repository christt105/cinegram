<template>
  <Teleport to="body">
    <div class="toast-stack" data-live-region @mouseenter="pause" @mouseleave="resume" @focusin="pause" @focusout="onFocusOut">
      <div class="toast-list" role="status" aria-live="polite" aria-relevant="additions">
        <div v-for="toast in polite" :key="toast.id" class="toast" :class="`toast-${toast.kind}`">
          <component :is="toast.kind === 'success' ? CircleCheck : Info" :size="18" class="toast-icon" aria-hidden="true" />
          <ToastBody :toast="toast" @dismiss="dismiss(toast.id)" />
        </div>
      </div>
      <div class="toast-list" role="alert" aria-live="assertive" aria-relevant="additions">
        <div v-for="toast in errors" :key="toast.id" class="toast toast-error">
          <CircleAlert :size="18" class="toast-icon" aria-hidden="true" />
          <ToastBody :toast="toast" @dismiss="dismiss(toast.id)" />
        </div>
      </div>
    </div>
  </Teleport>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { CircleAlert, CircleCheck, Info } from 'lucide-vue-next'
import ToastBody from './ToastBody.vue'
import { useNotifications } from '../composables/useNotifications'

/** Renders the toasts of useNotifications(): successes and info in a polite live region, errors in an alert one. Stays out of BaseModal's inert. */
const { toasts, dismiss, pause, resume } = useNotifications()

const polite = computed(() => toasts.value.filter(t => t.kind !== 'error'))
const errors = computed(() => toasts.value.filter(t => t.kind === 'error'))

const onFocusOut = (event: FocusEvent) => {
  const stack = event.currentTarget as HTMLElement
  if (!(event.relatedTarget instanceof Node) || !stack.contains(event.relatedTarget)) resume()
}
</script>

<style scoped>
.toast-stack {
  position: fixed;
  right: 24px;
  bottom: 24px;
  z-index: 1100;
  display: flex;
  flex-direction: column;
  gap: 8px;
  width: min(380px, calc(100vw - 32px));
  pointer-events: none;
}

.toast-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.toast {
  pointer-events: auto;
  display: flex;
  align-items: flex-start;
  gap: 10px;
  padding: 12px 12px 12px 14px;
  border-radius: var(--r-xl);
  background: var(--surface-container-highest);
  border: 1px solid var(--glass-border);
  border-left: 4px solid var(--outline);
  box-shadow: 0 10px 30px rgba(0, 0, 0, 0.5);
  color: var(--on-surface);
  animation: toast-in 0.18s ease-out;
}

.toast-success { border-left-color: var(--success); }
.toast-success .toast-icon { color: var(--success); }
.toast-info { border-left-color: var(--secondary); }
.toast-info .toast-icon { color: var(--secondary); }
.toast-error { border-left-color: var(--error); }
.toast-error .toast-icon { color: var(--error); }

.toast-icon {
  flex-shrink: 0;
  margin-top: 2px;
}

@keyframes toast-in {
  from { opacity: 0; transform: translateY(8px); }
  to { opacity: 1; transform: none; }
}

@media (prefers-reduced-motion: reduce) {
  .toast { animation: none; }
}

@media (max-width: 768px) {
  .toast-stack {
    right: 16px;
    left: 16px;
    bottom: 88px;
    width: auto;
  }
}
</style>
