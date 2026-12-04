<template>
  <span v-if="collection.local_exists" class="disk-chip on-disk" :title="collection.local_path ?? undefined">
    <HardDriveDownload :size="12" aria-hidden="true" /> On disk
  </span>
  <span
    v-else-if="collection.local_path"
    ref="chip"
    class="disk-chip broken"
    tabindex="0"
    :aria-describedby="tipId"
    @focus="placeTip"
    @mouseenter="placeTip"
  >
    <TriangleAlert :size="12" aria-hidden="true" /> Disk link broken
    <span :id="tipId" role="tooltip" class="disk-tip" :style="tipStyle">
      Downloaded to {{ collection.local_path }}, but no file is there any more. "Relink files on disk" in the title's More menu
      finds it again when Jellyfin has it under another name.
    </span>
  </span>
</template>

<script setup lang="ts">
import { ref, useId } from 'vue'
import { HardDriveDownload, TriangleAlert } from 'lucide-vue-next'
import type { TelegramCollection } from '../../api/cinegram'

/** Whether a Telegram collection's downloaded file is on disk: "On disk" when it exists, "Disk link broken" when its local path leads nowhere. */
defineProps<{ collection: TelegramCollection }>()

const tipId = useId()
const chip = ref<HTMLElement | null>(null)
const tipStyle = ref<Record<string, string>>({})

const GUTTER = 16
const TIP_WIDTH = 320

const placeTip = () => {
  const rect = chip.value?.getBoundingClientRect()
  if (!rect) return
  const viewport = document.documentElement.clientWidth
  const width = Math.min(TIP_WIDTH, viewport - 2 * GUTTER)
  const left = Math.min(0, viewport - GUTTER - rect.left - width)
  tipStyle.value = { width: `${width}px`, left: `${Math.max(left, GUTTER - rect.left)}px` }
}
</script>

<style scoped>
.disk-chip {
  position: relative;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 8px;
  border-radius: var(--r-full);
  font-size: 0.75rem;
  font-weight: 600;
  width: fit-content;
}
.disk-chip.on-disk {
  background: rgba(34, 197, 94, 0.14);
  color: #7ee2a8;
}
.disk-chip.broken {
  background: rgba(245, 191, 0, 0.14);
  color: var(--warning);
  cursor: help;
}
.disk-chip.broken:focus-visible {
  outline: 2px solid var(--warning);
  outline-offset: 2px;
}
.disk-tip {
  display: none;
  position: absolute;
  top: calc(100% + 6px);
  left: 0;
  z-index: 20;
  width: min(20rem, calc(100vw - 2rem));
  padding: 0.5rem 0.65rem;
  border-radius: var(--r-lg);
  background: var(--surface-container-high);
  border: 1px solid rgba(245, 191, 0, 0.35);
  color: var(--on-surface);
  font-size: 0.75rem;
  font-weight: 400;
  line-height: 1.4;
  overflow-wrap: anywhere;
  box-shadow: 0 8px 24px rgba(0, 0, 0, 0.45);
}
.disk-chip.broken:hover .disk-tip,
.disk-chip.broken:focus .disk-tip {
  display: block;
}
</style>
