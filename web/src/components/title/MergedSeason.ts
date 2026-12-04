import type { CatalogSeason } from '../../api/cinegram'
import type { SeasonVersions } from '../../api/versions'

/** One season number of a series with what Jellyfin, the catalogue and the version grouping know of it. */
export interface MergedSeason {
  number: number
  name: string
  /** The Jellyfin season with its `episodes`, when the series is in Jellyfin. */
  jellyfin: any | null
  catalog: CatalogSeason | null
  versions: SeasonVersions | null
}
