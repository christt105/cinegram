import { reactive, ref, watch, type Ref } from 'vue'
import { fetchSeriesVersions, type SeasonVersions } from '../api/versions'

/**
 * The versions of a catalogue series per season and the version chosen in each season. The first
 * version is chosen by default; after a refetch a season keeps the version holding the collections
 * of its previous choice, so renaming or moving keeps the selection.
 */
export function useSeriesVersions(seriesId: Readonly<Ref<number | null>>) {
  const versions = ref<SeasonVersions[] | null>(null)
  const selected = reactive<Record<number, string>>({})

  const reconcile = (previous: SeasonVersions[] | null) => {
    for (const season of versions.value ?? []) {
      const keys = season.versions.map(v => v.key)
      const current = selected[season.season]
      if (current && keys.includes(current)) continue
      const before = previous?.find(s => s.season === season.season)?.versions.find(v => v.key === current)
      const heir = before && season.versions.find(v => v.collection_ids.some(id => before.collection_ids.includes(id)))
      if (heir) selected[season.season] = heir.key
      else if (keys[0]) selected[season.season] = keys[0]
      else delete selected[season.season]
    }
  }

  const refresh = async () => {
    const id = seriesId.value
    if (id == null) {
      versions.value = null
      return
    }
    try {
      const data = await fetchSeriesVersions(id)
      if (id !== seriesId.value) return
      const previous = versions.value
      versions.value = data
      reconcile(previous)
    } catch (err) {
      console.error(err)
    }
  }

  watch(seriesId, () => {
    versions.value = null
    for (const key of Object.keys(selected)) delete selected[Number(key)]
    refresh()
  }, { immediate: true })

  const select = (season: number, key: string) => {
    selected[season] = key
  }

  return { versions, selected, refresh, select }
}
