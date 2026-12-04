<template>
  <a :href="fallbackHref" class="glass-button back-button" @click.prevent="goBack">
    <ArrowLeft :size="16" aria-hidden="true" /> Back
  </a>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { useRouter } from 'vue-router'
import { ArrowLeft } from 'lucide-vue-next'

/** Goes back to the previous page of the app, or to `fallback` when the page was opened directly. */
const props = defineProps<{
  fallback: string
}>()

const router = useRouter()
const fallbackHref = computed(() => router.resolve(props.fallback).href)

const goBack = () => {
  if (window.history.state?.back) router.back()
  else router.push(props.fallback)
}
</script>

<style scoped>
.back-button {
  text-decoration: none;
  min-height: 44px;
}
</style>
