import type { CatalogItem, TelegramCollection } from '../api/cinegram'

/** Every collection of a catalogue movie, or of every season pack and episode of a series. */
export const collectionsOf = (item: CatalogItem): TelegramCollection[] =>
  'seasons' in item
    ? item.seasons.flatMap(s => [...s.collections, ...s.episodes.flatMap(e => e.collections)])
    : item.collections

/** Total bytes of every file of the given collections, multi-part archives included. */
export const totalSize = (collections: readonly TelegramCollection[]) =>
  collections.reduce((sum, c) => sum + (c.files || []).reduce((s, f) => s + (f.filesize || 0), 0), 0)

/** When the most recent file of the given collections was stored, or null without files. */
export const latestCopy = (collections: readonly TelegramCollection[]): string | null => {
  let latest: string | null = null
  let latestTime = -Infinity
  for (const c of collections) {
    for (const f of c.files || []) {
      const time = new Date(f.created_at).getTime()
      if (time > latestTime) {
        latestTime = time
        latest = f.created_at
      }
    }
  }
  return latest
}

/** Whether at least one of the collections holds a file. */
export const hasFiles = (collections: readonly TelegramCollection[] | undefined) =>
  !!collections && collections.some(c => (c.files || []).length > 0)

/**
 * Backup state of a Jellyfin series: from its episode coverage when Jellyfin lists episodes,
 * otherwise from whether its Telegram match holds any file.
 */
export const seriesBackupState = (
  coverage: { episodes_total: number; episodes_backed: number } | undefined,
  match: CatalogItem | undefined,
): 'backed_up' | 'partial' | 'none' => {
  if (coverage && coverage.episodes_total > 0) {
    if (coverage.episodes_backed === coverage.episodes_total) return 'backed_up'
    return coverage.episodes_backed > 0 ? 'partial' : 'none'
  }
  return match && hasFiles(collectionsOf(match)) ? 'backed_up' : 'none'
}
