export type SortBy = 'latest_added' | 'popular' | 'alphabetical' | 'size'
export type TelegramFilter = 'all' | 'movies' | 'series'
export type PresenceFilter = 'all' | 'only_telegram' | 'in_jellyfin'
export type BackupFilter = 'all' | 'backed_up' | 'partial' | 'not_backed_up'

/** The sort options of a catalogue list, labelled after what each one really sorts by. */
export const sortOptions = (type: 'movies' | 'series' | 'telegram'): { value: SortBy; label: string }[] => [
  { value: 'latest_added', label: type === 'telegram' ? 'Copied to Telegram' : 'Added to Jellyfin' },
  { value: 'popular', label: 'Jellyfin rating' },
  { value: 'alphabetical', label: 'A-Z' },
  { value: 'size', label: type === 'telegram' ? 'Size' : 'Backup size' },
]
