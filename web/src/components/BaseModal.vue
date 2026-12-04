<template>
  <Teleport to="body">
    <div ref="overlay" class="modal-overlay" :class="{ sheet }" @mousedown.self="pressedOnBackdrop = true" @click.self="closeFromBackdrop">
      <div ref="panel" class="modal-panel" :role="role" aria-modal="true" :aria-labelledby="titleId" :aria-describedby="describedby ?? undefined" :style="{ maxWidth }" @mousedown="pressedOnBackdrop = false">
        <div class="modal-header">
          <div>
            <h2 :id="titleId" ref="heading" tabindex="-1">{{ title }}</h2>
            <p v-if="subtitle" class="modal-subtitle">{{ subtitle }}</p>
          </div>
          <button type="button" class="glass-button modal-close" title="Close" aria-label="Close" @click="emit('close')">
            <X :size="16" aria-hidden="true" />
          </button>
        </div>

        <div ref="body" class="modal-body">
          <slot />
        </div>

        <div v-if="$slots.footer" class="modal-footer">
          <slot name="footer" />
        </div>
      </div>
    </div>
  </Teleport>
</template>

<script lang="ts">
interface OpenModal {
  id: symbol
  overlay: HTMLElement | null
}

const openModals: OpenModal[] = []
const inertedByModals = new Set<Element>()

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
const FORM_FIELD = 'input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled])'

const isVisible = (el: Element) => el.getClientRects().length > 0

function syncInert() {
  for (const el of inertedByModals) el.removeAttribute('inert')
  inertedByModals.clear()
  const top = openModals[openModals.length - 1]?.overlay
  if (!top) return
  for (const el of Array.from(document.body.children)) {
    if (el === top || el.hasAttribute('inert') || el.hasAttribute('data-live-region')) continue
    el.setAttribute('inert', '')
    inertedByModals.add(el)
  }
}
</script>

<script setup lang="ts">
import { ref, useId, onMounted, onBeforeUnmount } from 'vue'
import { X } from 'lucide-vue-next'

/** Overlay, panel, header with title, subtitle and close button, and a footer slot for the actions. Closes on Escape and on a click on the backdrop. Moves focus into the dialog, keeps Tab inside the top-most one, makes the rest of the page inert (except live regions marked `data-live-region`) and gives focus back to the opener on close. */
withDefaults(defineProps<{
  title: string
  subtitle?: string | null
  maxWidth?: string
  role?: 'dialog' | 'alertdialog'
  /** Id of the element that describes the dialog. */
  describedby?: string | null
  /** On phones, slide up from the bottom edge as a sheet. */
  sheet?: boolean
}>(), {
  subtitle: null,
  maxWidth: '600px',
  role: 'dialog',
  describedby: null,
  sheet: false
})

const emit = defineEmits<{
  close: []
}>()

const titleId = useId()
const pressedOnBackdrop = ref(false)
const overlay = ref<HTMLElement | null>(null)
const panel = ref<HTMLElement | null>(null)
const heading = ref<HTMLElement | null>(null)
const body = ref<HTMLElement | null>(null)

const closeFromBackdrop = () => {
  if (pressedOnBackdrop.value) emit('close')
  pressedOnBackdrop.value = false
}

const entry: OpenModal = { id: Symbol(), overlay: null }
let opener: HTMLElement | null = null

const isTopMost = () => openModals[openModals.length - 1] === entry

const trapTab = (event: KeyboardEvent) => {
  if (!panel.value) return
  const focusables = Array.from(panel.value.querySelectorAll<HTMLElement>(FOCUSABLE)).filter(isVisible)
  if (focusables.length === 0) {
    event.preventDefault()
    heading.value?.focus()
    return
  }
  const first = focusables[0]
  const last = focusables[focusables.length - 1]
  const active = document.activeElement
  const inside = active instanceof Node && panel.value.contains(active)
  if (event.shiftKey && (!inside || active === first || active === heading.value)) {
    event.preventDefault()
    last.focus()
  } else if (!event.shiftKey && (!inside || active === last)) {
    event.preventDefault()
    first.focus()
  }
}

const onKeydown = (event: KeyboardEvent) => {
  if (!isTopMost()) return
  if (event.key === 'Escape') {
    event.preventDefault()
    emit('close')
  } else if (event.key === 'Tab') {
    trapTab(event)
  }
}

onMounted(() => {
  opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
  entry.overlay = overlay.value
  openModals.push(entry)
  syncInert()
  document.addEventListener('keydown', onKeydown)
  const field = Array.from(body.value?.querySelectorAll<HTMLElement>(FORM_FIELD) ?? []).find(isVisible)
  const target = field ?? heading.value
  target?.focus()
})

onBeforeUnmount(() => {
  openModals.splice(openModals.indexOf(entry), 1)
  syncInert()
  document.removeEventListener('keydown', onKeydown)
  if (opener?.isConnected) opener.focus()
})
</script>

<style scoped>
.modal-overlay {
  position: fixed;
  inset: 0;
  background: rgba(0, 0, 0, 0.8);
  display: flex;
  align-items: center;
  justify-content: center;
  z-index: 1000;
  backdrop-filter: blur(8px);
  padding: 1rem;
}

.modal-panel {
  width: 100%;
  max-height: 85vh;
  display: flex;
  flex-direction: column;
  gap: 1rem;
  padding: 1.5rem;
  background: rgba(17, 24, 39, 0.95);
  border: 1px solid rgba(255, 255, 255, 0.1);
  border-radius: 16px;
  box-shadow: 0 20px 25px -5px rgba(0, 0, 0, 0.5);
  overflow: hidden;
}

.modal-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 1rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.08);
  padding-bottom: 0.75rem;
}

.modal-header h2 {
  margin: 0;
  font-size: 1.2rem;
  color: #fff;
}

.modal-header h2:focus {
  outline: none;
}

.modal-subtitle {
  margin: 0.25rem 0 0 0;
  font-size: 0.85rem;
  color: var(--secondary);
}

.modal-close {
  padding: 0;
  border-radius: 50%;
  width: 28px;
  height: 28px;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 14px;
  flex-shrink: 0;
}

.modal-body {
  display: flex;
  flex-direction: column;
  gap: 1rem;
  flex: 1 1 auto;
  min-height: 0;
}

.modal-footer {
  display: flex;
  justify-content: flex-end;
  gap: 0.75rem;
  border-top: 1px solid rgba(255, 255, 255, 0.08);
  padding-top: 0.75rem;
}

@media (max-width: 768px) {
  .modal-overlay.sheet {
    align-items: flex-end;
    padding: 0;
  }

  .modal-overlay.sheet .modal-panel {
    max-width: none !important;
    max-height: 90vh;
    border-radius: 16px 16px 0 0;
    border-bottom: none;
    padding-bottom: calc(1.5rem + env(safe-area-inset-bottom));
    overflow-y: auto;
  }

  .modal-overlay.sheet .modal-close {
    width: 44px;
    height: 44px;
  }

  .modal-overlay.sheet .modal-footer .glass-button {
    min-height: 44px;
    flex: 1 1 0;
    justify-content: center;
  }
}
</style>
