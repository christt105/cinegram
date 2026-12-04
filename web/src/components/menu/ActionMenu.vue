<template>
  <span class="action-menu">
    <button
      ref="trigger"
      type="button"
      class="glass-button menu-trigger"
      :class="{ 'btn-sm': small, 'icon-only': !text }"
      aria-haspopup="menu"
      :aria-expanded="open"
      :aria-controls="open ? menuId : undefined"
      :aria-label="label"
      :title="text ? undefined : label"
      @click="toggle"
      @keydown="onTriggerKeydown"
    >
      <MoreHorizontal :size="small ? 14 : 16" aria-hidden="true" />
      <span v-if="text">{{ text }}</span>
    </button>
    <Teleport to="body">
      <div
        v-if="open"
        :id="menuId"
        ref="menu"
        class="menu-popup"
        role="menu"
        :aria-label="label"
        :style="position"
        @keydown="onMenuKeydown"
      >
        <button
          v-for="(item, index) in items"
          :key="item.label"
          :ref="el => setItemRef(el, index)"
          type="button"
          role="menuitem"
          tabindex="-1"
          class="menu-item"
          :class="{ danger: item.danger }"
          :aria-disabled="item.disabled ? 'true' : undefined"
          @click="choose(item)"
        >
          <component :is="item.icon" v-if="item.icon" :size="16" aria-hidden="true" />
          <span>{{ item.label }}</span>
        </button>
      </div>
    </Teleport>
  </span>
</template>

<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref, useId } from 'vue'
import type { ComponentPublicInstance } from 'vue'
import { MoreHorizontal } from 'lucide-vue-next'
import type { MenuItem } from './menuItem'

/** A button that opens a menu of actions. Arrow keys, Home and End move between entries; Escape, Tab and a click outside close it and give focus back to the button. */
const props = withDefaults(defineProps<{
  /** Accessible name of the button and the menu, with context (e.g. "More actions for S01E03 (1080p)"). */
  label: string
  /** Visible text next to the icon; without it the button shows only the icon. */
  text?: string | null
  items: MenuItem[]
  small?: boolean
}>(), {
  text: null,
  small: false
})

const open = ref(false)
const menuId = useId()
const trigger = ref<HTMLButtonElement | null>(null)
const menu = ref<HTMLElement | null>(null)
const itemRefs: HTMLElement[] = []
const position = ref<Record<string, string>>({})

const setItemRef = (el: Element | ComponentPublicInstance | null, index: number) => {
  if (el instanceof HTMLElement) itemRefs[index] = el
}

const focusItem = (index: number) => {
  const count = props.items.length
  if (count === 0) return
  itemRefs[((index % count) + count) % count]?.focus()
}

const focusedIndex = () => itemRefs.findIndex(el => el === document.activeElement)

const place = () => {
  if (!trigger.value || !menu.value) return
  const margin = 8
  const anchor = trigger.value.getBoundingClientRect()
  const width = menu.value.offsetWidth
  const height = menu.value.offsetHeight
  const viewportWidth = document.documentElement.clientWidth
  const viewportHeight = window.innerHeight
  const nav = document.querySelector('.sidebar')?.getBoundingClientRect()
  const bottomLimit = nav && nav.top > viewportHeight / 2 ? nav.top : viewportHeight
  let left = anchor.right - width
  if (left < margin) left = Math.min(anchor.left, viewportWidth - width - margin)
  left = Math.max(margin, left)
  let top = anchor.bottom + 4
  if (top + height > bottomLimit - margin && anchor.top - height - 4 >= margin) top = anchor.top - height - 4
  position.value = { left: `${left}px`, top: `${top}px` }
}

const show = async (focus: 'first' | 'last') => {
  open.value = true
  await nextTick()
  place()
  focusItem(focus === 'first' ? 0 : props.items.length - 1)
  document.addEventListener('pointerdown', onOutsidePointer, true)
  window.addEventListener('scroll', onViewportChange, true)
  window.addEventListener('resize', onViewportChange)
}

const close = (returnFocus = true) => {
  if (!open.value) return
  open.value = false
  document.removeEventListener('pointerdown', onOutsidePointer, true)
  window.removeEventListener('scroll', onViewportChange, true)
  window.removeEventListener('resize', onViewportChange)
  if (returnFocus) trigger.value?.focus({ preventScroll: true })
}

const toggle = () => {
  if (open.value) close()
  else show('first')
}

const choose = (item: MenuItem) => {
  if (item.disabled) return
  close()
  item.onSelect()
}

const onTriggerKeydown = (event: KeyboardEvent) => {
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault()
    show(event.key === 'ArrowDown' ? 'first' : 'last')
  }
}

const onMenuKeydown = (event: KeyboardEvent) => {
  switch (event.key) {
    case 'ArrowDown':
      event.preventDefault()
      focusItem(focusedIndex() + 1)
      break
    case 'ArrowUp':
      event.preventDefault()
      focusItem(focusedIndex() - 1)
      break
    case 'Home':
      event.preventDefault()
      focusItem(0)
      break
    case 'End':
      event.preventDefault()
      focusItem(props.items.length - 1)
      break
    case 'Escape':
      event.preventDefault()
      event.stopPropagation()
      close()
      break
    case 'Tab':
      close()
      break
  }
}

const onOutsidePointer = (event: PointerEvent) => {
  const target = event.target as Node | null
  if (target && (menu.value?.contains(target) || trigger.value?.contains(target))) return
  close()
  setTimeout(() => {
    const active = document.activeElement
    if (!active || active === document.body) trigger.value?.focus({ preventScroll: true })
  })
}

const onViewportChange = (event: Event) => {
  if (event.type === 'scroll' && menu.value && event.target instanceof Node && menu.value.contains(event.target)) return
  close(false)
}

onBeforeUnmount(() => close(false))
</script>

<style scoped>
.action-menu {
  display: inline-flex;
}

.menu-trigger {
  justify-content: center;
}

.menu-trigger.icon-only {
  padding: 8px 10px;
}

.menu-trigger.btn-sm {
  padding: 4px 10px;
  font-size: 0.8rem;
}

.menu-trigger.btn-sm.icon-only {
  padding: 4px 6px;
}

.menu-trigger[aria-expanded='true'] {
  border-color: var(--primary);
  color: var(--primary);
}

.menu-popup {
  position: fixed;
  z-index: 900;
  min-width: 200px;
  max-width: calc(100vw - 16px);
  display: flex;
  flex-direction: column;
  padding: 6px;
  background: var(--surface-container-high);
  border: 1px solid var(--outline-variant);
  border-radius: var(--r-lg);
  box-shadow: 0 12px 32px rgba(0, 0, 0, 0.6);
}

.menu-item {
  display: flex;
  align-items: center;
  gap: 10px;
  min-height: 36px;
  padding: 6px 12px;
  border: none;
  border-radius: var(--r-sm);
  background: transparent;
  color: var(--on-surface);
  font: inherit;
  font-size: 0.9rem;
  font-weight: 500;
  text-align: left;
  cursor: pointer;
}

.menu-item:hover,
.menu-item:focus-visible {
  background: var(--surface-container-highest);
  outline: none;
}

.menu-item:focus-visible {
  box-shadow: inset 0 0 0 2px var(--primary);
}

.menu-item.danger {
  color: var(--error);
}

.menu-item[aria-disabled='true'] {
  opacity: 0.5;
  cursor: not-allowed;
}

@media (max-width: 768px) {
  .menu-trigger {
    min-width: 44px;
    min-height: 44px;
  }

  .menu-item {
    min-height: 44px;
  }
}
</style>
