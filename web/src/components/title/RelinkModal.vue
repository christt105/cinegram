<template>
  <BaseModal title="Relink files on disk" :subtitle="title" max-width="620px" :describedby="introId" sheet @close="emit('close')">
    <p :id="introId" class="intro">
      Points each Telegram copy whose linked file is missing on disk at the Jellyfin file of the same
      {{ mediaType === 'tv' ? 'episode' : 'movie' }} with exactly the same size. Only the link in Cinegram changes; no file is moved,
      renamed or deleted.
    </p>

    <div class="relink-scroll" tabindex="0" role="region" aria-label="Relink changes">
      <p v-if="loading" class="state-line" role="status">Looking for the files...</p>
      <p v-else-if="error" class="state-line error" role="alert">{{ error }}</p>
      <template v-else-if="plan">
        <section class="relink-group" :aria-labelledby="changedId">
          <h3 :id="changedId" class="group-heading">
            {{ plan.changed.length ? `${plan.changed.length} ${plan.changed.length === 1 ? 'copy' : 'copies'} to relink` : 'Nothing to relink' }}
          </h3>
          <ul v-if="plan.changed.length" class="relink-list">
            <li v-for="c in plan.changed" :key="c.collection_id">
              <span class="item-head">{{ labelOf(c) }}</span>
              <span class="path old"><span class="path-tag">Was</span> {{ c.old_path ? fileName(c.old_path) : 'not linked' }}</span>
              <span class="path new"><span class="path-tag">Now</span> {{ fileName(c.new_path) }}</span>
            </li>
          </ul>
        </section>

        <section v-if="plan.unresolved.length" class="relink-group" :aria-labelledby="unresolvedId">
          <h3 :id="unresolvedId" class="group-heading">{{ plan.unresolved.length }} left as they are</h3>
          <ul class="relink-list">
            <li v-for="u in plan.unresolved" :key="u.collection_id">
              <span class="item-head">{{ labelOf(u) }}</span>
              <span class="reason">{{ reasons[u.reason] }}</span>
            </li>
          </ul>
        </section>
      </template>
    </div>

    <template #footer>
      <button type="button" class="glass-button" @click="emit('close')">Cancel</button>
      <button type="button" class="glass-button primary" :disabled="!plan?.changed.length || applying" @click="apply">
        {{ applying ? 'Relinking…' : plan?.changed.length ? `Relink ${plan.changed.length}` : 'Relink' }}
      </button>
    </template>
  </BaseModal>
</template>

<script setup lang="ts">
import { onMounted, ref, useId } from 'vue'
import BaseModal from '../BaseModal.vue'
import { relinkTitle, type RelinkPlan, type RelinkReason, type TitleMediaType } from '../../api/titles'
import { useNotifications } from '../../composables/useNotifications'

/** Shows what relinking a title's Telegram copies to their files on disk would change, then applies it. */
const props = defineProps<{
  mediaType: TitleMediaType
  tmdbId: string
  title: string | null
}>()
const emit = defineEmits<{ close: []; relinked: [] }>()

const notify = useNotifications()
const introId = useId()
const changedId = useId()
const unresolvedId = useId()

const plan = ref<RelinkPlan | null>(null)
const loading = ref(true)
const error = ref<string | null>(null)
const applying = ref(false)

const reasons: Record<RelinkReason, string> = {
  multiple_files: 'Split into several files on Telegram, so no single file on disk can match it.',
  ambiguous: 'More than one file on disk has its size, or another copy wants the same file.',
  already_linked: 'The file of its size is already linked to another copy.',
  no_match: props.mediaType === 'tv' ? 'No Jellyfin file of its episode has exactly its size.' : 'No Jellyfin version of the movie has exactly its size.',
  never_linked: 'Never linked to a file on disk. The Jellyfin file of its size may be the original it was uploaded from, so it is not linked.',
}

const pad = (n: number) => String(n).padStart(2, '0')
const fileName = (path: string) => path.split(/[\\/]/).pop() || path
const labelOf = (c: { name: string | null; season: number | null; episode: number | null; collection_id: number }) => {
  const code = c.season != null && c.episode != null ? `S${pad(c.season)}E${pad(c.episode)}` : c.season != null ? `Season ${c.season} pack` : null
  const name = c.name || `Collection ${c.collection_id}`
  return code ? `${code} · ${name}` : name
}

onMounted(async () => {
  try {
    plan.value = await relinkTitle(props.mediaType, props.tmdbId, false)
  } catch (err) {
    console.error(err)
    error.value = err instanceof Error ? err.message : 'Could not look for the files.'
  } finally {
    loading.value = false
  }
})

const apply = async () => {
  applying.value = true
  try {
    const result = await relinkTitle(props.mediaType, props.tmdbId, true)
    const n = result.changed.length
    const left = result.unresolved.length
    notify.success(`Relinked ${n} ${n === 1 ? 'copy' : 'copies'} to their files on disk${left ? `; ${left} left as they are` : ''}.`)
    emit('relinked')
  } catch (err) {
    console.error(err)
    notify.error('Error relinking the files.')
  } finally {
    applying.value = false
  }
}
</script>

<style scoped>
.relink-scroll {
  flex: 1 1 auto;
  min-height: 0;
  overflow-y: auto;
  padding-right: 0.25rem;
}
.relink-scroll:focus-visible {
  outline: 2px solid var(--primary);
  outline-offset: 2px;
}
.intro {
  margin: 0 0 1rem;
  font-size: 0.85rem;
  color: var(--on-surface-variant);
}
.state-line {
  margin: 0;
  color: var(--on-surface-variant);
}
.state-line.error {
  color: var(--error);
}
.relink-group + .relink-group {
  margin-top: 1.1rem;
}
.group-heading {
  margin: 0 0 0.5rem;
  font-size: 0.95rem;
  font-weight: 700;
}
.relink-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.4rem;
}
.relink-list li {
  display: flex;
  flex-direction: column;
  gap: 0.15rem;
  padding: 0.45rem 0.6rem;
  border-radius: var(--r-lg);
  background: rgba(0, 0, 0, 0.2);
  border: 1px solid rgba(255, 255, 255, 0.04);
  font-size: 0.8rem;
  min-width: 0;
}
.item-head {
  font-weight: 600;
}
.path,
.reason {
  color: var(--on-surface-variant);
  overflow-wrap: anywhere;
}
.path-tag {
  display: inline-block;
  min-width: 2.5rem;
  font-weight: 600;
  color: var(--on-surface);
}
.path.new {
  color: #7ee2a8;
}
</style>
