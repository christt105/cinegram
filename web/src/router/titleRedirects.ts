import type { NavigationGuardWithThis, RouteLocationNormalized } from 'vue-router'
import { apiUrl } from '../config'
import { fetchJellyfinTmdbId } from '../api/jellyfin'
import { titlePath, type TitleMediaType } from '../api/titles'

const mediaTypeOf = (type: string): TitleMediaType => (type === 'movies' ? 'movie' : 'tv')

const toTitle = (to: RouteLocationNormalized, tmdbId: number) => ({
  path: titlePath(mediaTypeOf(String(to.params.type)), tmdbId),
  hash: to.hash,
  replace: true,
})

/** Sends `/item/{movies|series}/:id` to the title page of the catalogue item's TMDB id; without one the old page stays. */
export const catalogTitleRedirect: NavigationGuardWithThis<undefined> = async (to) => {
  const kind = to.params.type === 'movies' ? 'movies' : 'series'
  try {
    const res = await fetch(`${apiUrl}/${kind}/${to.params.id}`)
    if (!res.ok) return true
    const item = await res.json()
    return typeof item?.tmdb_id === 'number' ? toTitle(to, item.tmdb_id) : true
  } catch {
    return true
  }
}

/** Sends `/jellyfin/{movies|series}/:id` to the title page of the Jellyfin item's TMDB id; without one the old page stays. */
export const jellyfinTitleRedirect: NavigationGuardWithThis<undefined> = async (to) => {
  const tmdbId = await fetchJellyfinTmdbId(String(to.params.id))
  return tmdbId != null ? toTitle(to, tmdbId) : true
}
