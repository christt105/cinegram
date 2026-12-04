import { onBeforeUnmount, ref, watch, computed } from 'vue'
import { normalizeText } from '../utils/normalize'
import { titlePath } from '../api/titles'

export type CatalogTab = 'movies' | 'series' | 'telegram'

export interface CrossTabMatch {
  key: string
  title: string
  year: number | null
  /** Type shown next to a Telegram Library match, where movies and series mix. */
  kind: string | null
  to: string
}

export interface CrossTabGroup {
  tab: CatalogTab
  label: string
  to: string
  total: number
  matches: CrossTabMatch[]
}

export const TAB_LABELS: Record<CatalogTab, string> = {
  movies: 'Movies',
  series: 'Series',
  telegram: 'Telegram Library',
}

const MAX_MATCHES = 5
const DEBOUNCE_MS = 250

interface Sources {
  type: () => CatalogTab
  query: () => string
  jellyfinItems: () => any[]
  telegramMovies: () => any[]
  telegramSeries: () => any[]
}

/** Titles of the other catalogue tabs whose name contains the search query, after typing settles. */
export function useCrossTabMatches(sources: Sources) {
  const settledQuery = ref(sources.query())
  let timer: ReturnType<typeof setTimeout> | null = null

  watch(sources.query, (query) => {
    if (timer) clearTimeout(timer)
    timer = setTimeout(() => { settledQuery.value = query }, DEBOUNCE_MS)
  })

  onBeforeUnmount(() => {
    if (timer) clearTimeout(timer)
  })

  const candidatesOf = (tab: CatalogTab): CrossTabMatch[] => {
    if (tab === 'telegram') {
      return [
        ...(sources.telegramMovies() || []).map(m => ({
          key: `tg-movie-${m.id}`, title: m.title, year: m.release_year ?? null, kind: 'Movie', to: m.tmdb_id != null ? titlePath('movie', m.tmdb_id) : `/item/movies/${m.id}`,
        })),
        ...(sources.telegramSeries() || []).map(s => ({
          key: `tg-series-${s.id}`, title: s.manual_title, year: s.release_year ?? null, kind: 'Series', to: s.tmdb_id != null ? titlePath('tv', s.tmdb_id) : `/item/series/${s.id}`,
        })),
      ]
    }
    const wanted = tab === 'movies' ? 'movie' : 'series'
    return (sources.jellyfinItems() || [])
      .filter(item => item.type === wanted)
      .map(item => ({ key: item.id, title: item.title, year: item.year ?? null, kind: null, to: item.tmdbId != null ? titlePath(tab === 'movies' ? 'movie' : 'tv', item.tmdbId) : `/jellyfin/${tab}/${item.id}` }))
  }

  const groups = computed<CrossTabGroup[]>(() => {
    const query = normalizeText(settledQuery.value || '').trim()
    if (!query) return []
    const current = sources.type()
    return (Object.keys(TAB_LABELS) as CatalogTab[])
      .filter(tab => tab !== current)
      .map(tab => {
        const found = candidatesOf(tab).filter(c => c.title && normalizeText(c.title).includes(query))
        found.sort((a, b) => a.title.localeCompare(b.title))
        return { tab, label: TAB_LABELS[tab], to: `/${tab}`, total: found.length, matches: found.slice(0, MAX_MATCHES) }
      })
      .filter(group => group.total > 0)
  })

  return { groups }
}
