import { languageLabel, type VersionModel } from './versions'

/** A technical field of a version that can differ from its sibling versions. */
export type VersionField = 'resolution' | 'hdr' | 'videoCodec' | 'audio' | 'subtitles'

const splitStored = (stored: string | null) =>
  (stored ?? '').split(/[,;/\s]+/).filter(Boolean)

const unique = (labels: (string | null)[]) => [...new Set(labels.filter((l): l is string => !!l))].sort()

/** Audio or subtitle languages of a version as readable names, from its tracks or from the stored field. */
export const languagesOfVersion = (version: VersionModel, kind: 'audio' | 'subtitles'): string[] => {
  if (version.probed) return unique(version[kind].map(t => languageLabel(t.language)))
  return unique(splitStored(kind === 'audio' ? version.storedAudioLanguages : version.storedSubtitleLanguages).map(languageLabel))
}

const valueOf = (version: VersionModel, field: VersionField): string | null => {
  if (field === 'audio' || field === 'subtitles') {
    const languages = languagesOfVersion(version, field)
    return languages.length ? languages.join(',') : null
  }
  if (field === 'hdr') return version.probed ? (version.hdr ?? 'SDR') : null
  return version[field]
}

const FIELDS: VersionField[] = ['resolution', 'hdr', 'videoCodec', 'audio', 'subtitles']

/**
 * For each version, the fields whose value no other version of the same episode shares. A version without a value
 * for a field (never probed) neither differs nor makes the others differ.
 */
export const differingFields = (versions: readonly VersionModel[]): Set<VersionField>[] => {
  const result = versions.map(() => new Set<VersionField>())
  if (versions.length < 2) return result
  for (const field of FIELDS) {
    const values = versions.map(v => valueOf(v, field))
    values.forEach((value, i) => {
      if (value === null) return
      const others = values.filter((other, j) => j !== i && other !== null)
      if (others.length > 0 && !others.includes(value)) result[i].add(field)
    })
  }
  return result
}
