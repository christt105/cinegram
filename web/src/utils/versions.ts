import type { TelegramCollection } from '../api/cinegram'

/** One audio or subtitle track of a version. */
export interface VersionTrack {
  language: string | null
  codec: string | null
  /** "5.1", "stereo" or "6 ch"; audio only. */
  channels: string | null
  title: string | null
  isDefault: boolean
  forced: boolean
}

/** A version of a title, the same shape whether it comes from a Jellyfin media source or a Telegram collection. */
export interface VersionModel {
  name: string
  fileName: string | null
  container: string | null
  size: number | null
  durationSeconds: number | null
  width: number | null
  height: number | null
  /** "4K", "1080p", ... from the video stream, or the stored quality. */
  resolution: string | null
  /** "HDR10", "HLG", "Dolby Vision"; null for SDR or unknown. */
  hdr: string | null
  videoCodec: string | null
  videoBitrate: number | null
  bitrate: number | null
  audio: VersionTrack[]
  subtitles: VersionTrack[]
  /** Audio and subtitle languages stored on a collection without technical data. */
  storedAudioLanguages: string | null
  storedSubtitleLanguages: string | null
  /** True when the tracks come from probing the file, false when only stored fields are known. */
  probed: boolean
}

const num = (value: unknown): number | null => {
  const n = typeof value === 'string' ? parseFloat(value) : typeof value === 'number' ? value : NaN
  return Number.isFinite(n) && n > 0 ? n : null
}

/** "4K", "1440p", "1080p", "720p", "576p", "480p" or "SD" from the frame size; wide films count by width. */
export const resolutionOf = (width: number | null, height: number | null): string | null => {
  if (!width && !height) return null
  const w = width ?? 0
  const h = height ?? 0
  if (w >= 3800 || h >= 2100) return '4K'
  if (w >= 2500 || h >= 1400) return '1440p'
  if (w >= 1900 || h >= 1000) return '1080p'
  if (w >= 1200 || h >= 700) return '720p'
  if (h >= 560) return '576p'
  if (h >= 470) return '480p'
  return 'SD'
}

const CODEC_NAMES: Record<string, string> = {
  h264: 'H.264', avc: 'H.264', hevc: 'HEVC', h265: 'HEVC', av1: 'AV1', vp9: 'VP9', mpeg4: 'MPEG-4', mpeg2video: 'MPEG-2',
  aac: 'AAC', ac3: 'Dolby Digital', eac3: 'Dolby Digital+', dts: 'DTS', truehd: 'TrueHD', flac: 'FLAC', opus: 'Opus',
  mp3: 'MP3', vorbis: 'Vorbis', subrip: 'SRT', srt: 'SRT', ass: 'ASS', ssa: 'SSA', webvtt: 'WebVTT',
  hdmv_pgs_subtitle: 'PGS', pgssub: 'PGS', dvd_subtitle: 'VobSub', dvdsub: 'VobSub', mov_text: 'MOV text',
}

export const codecLabel = (codec: string | null | undefined): string | null => {
  if (!codec) return null
  return CODEC_NAMES[codec.toLowerCase()] ?? codec.toUpperCase()
}

let languageNames: Intl.DisplayNames | null | undefined

/** "Spanish" for "spa" or "es"; the code itself when the browser does not know it. */
export const languageLabel = (code: string | null | undefined): string | null => {
  if (!code || code === 'und') return null
  if (languageNames === undefined) {
    try {
      languageNames = new Intl.DisplayNames(['en'], { type: 'language' })
    } catch {
      languageNames = null
    }
  }
  try {
    const name = languageNames?.of(code)
    if (name && name.toLowerCase() !== code.toLowerCase()) return name
  } catch {
    return code
  }
  return code
}

const channelsLabel = (layout: string | null | undefined, channels: number | null | undefined): string | null => {
  if (layout) return layout.replace(/\(side\)$/, '')
  if (!channels) return null
  if (channels === 1) return 'mono'
  if (channels === 2) return 'stereo'
  if (channels === 6) return '5.1'
  if (channels === 8) return '7.1'
  return `${channels} ch`
}

const fileNameOf = (path: string | null | undefined) => (path ? path.split(/[\\/]/).pop() || null : null)

const emptyVersion = (name: string): VersionModel => ({
  name, fileName: null, container: null, size: null, durationSeconds: null, width: null, height: null,
  resolution: null, hdr: null, videoCodec: null, videoBitrate: null, bitrate: null, audio: [], subtitles: [],
  storedAudioLanguages: null, storedSubtitleLanguages: null, probed: false,
})

const jellyfinHdr = (video: any): string | null => {
  const type = String(video?.VideoRangeType ?? '')
  if (/^DOVI/i.test(type)) return 'Dolby Vision'
  if (/HDR10Plus/i.test(type)) return 'HDR10+'
  if (/HLG/i.test(type)) return 'HLG'
  if (/HDR/i.test(type) || video?.VideoRange === 'HDR') return 'HDR10'
  return null
}

/** A Jellyfin `MediaSource` with its `MediaStreams`. */
export function versionFromJellyfin(source: any, fallbackName = 'Version'): VersionModel {
  const fileName = fileNameOf(source?.Path)
  const name: string = source?.Name || ''
  const version = emptyVersion((/\p{L}/u.test(name) ? name : '') || fileName || name || fallbackName)
  const streams: any[] = source?.MediaStreams || []
  const video = streams.find(s => s.Type === 'Video')
  version.fileName = fileName
  version.container = source?.Container ?? null
  version.size = num(source?.Size)
  version.durationSeconds = source?.RunTimeTicks ? source.RunTimeTicks / 10_000_000 : null
  version.bitrate = num(source?.Bitrate)
  if (video) {
    version.width = num(video.Width)
    version.height = num(video.Height)
    version.resolution = resolutionOf(version.width, version.height)
    version.hdr = jellyfinHdr(video)
    version.videoCodec = codecLabel(video.Codec)
    version.videoBitrate = num(video.BitRate)
  }
  const track = (s: any): VersionTrack => ({
    language: s.Language ?? null,
    codec: codecLabel(s.Codec),
    channels: s.Type === 'Audio' ? channelsLabel(s.ChannelLayout, s.Channels) : null,
    title: s.Title ?? null,
    isDefault: !!s.IsDefault,
    forced: !!s.IsForced,
  })
  version.audio = streams.filter(s => s.Type === 'Audio').map(track)
  version.subtitles = streams.filter(s => s.Type === 'Subtitle').map(track)
  version.probed = streams.length > 0
  return version
}

const ffprobeHdr = (video: any): string | null => {
  const transfer = String(video?.color_transfer ?? '').toLowerCase()
  const sideData: any[] = video?.side_data_list || []
  if (sideData.some(d => /dovi|dolby vision/i.test(String(d?.side_data_type ?? '')))) return 'Dolby Vision'
  if (transfer === 'smpte2084') return 'HDR10'
  if (transfer === 'arib-std-b67') return 'HLG'
  return null
}

const parseProbe = (technicalMetadata: string | null): any | null => {
  if (!technicalMetadata) return null
  try {
    const meta = JSON.parse(technicalMetadata)
    return meta && Array.isArray(meta.streams) ? meta : null
  } catch {
    return null
  }
}

/**
 * A Telegram collection: its ffprobe output (`technical_metadata`) when it has one, otherwise the
 * stored quality, codec and languages. The size is the sum of its files.
 */
export function versionFromCollection(collection: TelegramCollection, fallbackName = 'Full Backup'): VersionModel {
  const version = emptyVersion(collection.name || collection.quality || fallbackName)
  const files = collection.files || []
  version.fileName = files.length === 1 ? files[0].filename : null
  version.size = files.reduce((sum, f) => sum + (f.filesize || 0), 0) || null
  version.resolution = collection.quality
  version.videoCodec = collection.codec
  version.storedAudioLanguages = collection.audio_languages
  version.storedSubtitleLanguages = collection.subtitle_languages

  const meta = parseProbe(collection.technical_metadata)
  if (!meta) return version

  const streams: any[] = meta.streams
  const format = meta.format || {}
  const tagOf = (s: any, key: string) => s?.tags?.[key] ?? s?.tags?.[key.toUpperCase()] ?? null
  const video = streams.find(s => s.codec_type === 'video' && !s.disposition?.attached_pic)
  version.container = format.format_name ? String(format.format_name).split(',')[0].replace('matroska', 'mkv') : null
  version.durationSeconds = num(format.duration)
  version.bitrate = num(format.bit_rate)
  if (!version.size) version.size = num(format.size)
  if (video) {
    version.width = num(video.width)
    version.height = num(video.height)
    version.resolution = resolutionOf(version.width, version.height) ?? collection.quality
    version.hdr = ffprobeHdr(video)
    version.videoCodec = codecLabel(video.codec_name) ?? collection.codec
    version.videoBitrate = num(video.bit_rate) ?? num(tagOf(video, 'BPS'))
  }
  const track = (s: any): VersionTrack => ({
    language: tagOf(s, 'language'),
    codec: codecLabel(s.codec_name),
    channels: s.codec_type === 'audio' ? channelsLabel(s.channel_layout, s.channels) : null,
    title: tagOf(s, 'title'),
    isDefault: !!s.disposition?.default,
    forced: !!s.disposition?.forced,
  })
  version.audio = streams.filter(s => s.codec_type === 'audio').map(track)
  version.subtitles = streams.filter(s => s.codec_type === 'subtitle').map(track)
  version.probed = true
  return version
}

/** "1 h 43 min" or "24 min". */
export const formatDuration = (seconds: number | null | undefined): string | null => {
  if (!seconds) return null
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) return `${minutes} min`
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  return m ? `${h} h ${m} min` : `${h} h`
}

/** "3.9 Mbps" or "640 kbps". */
export const formatBitrate = (bitsPerSecond: number | null | undefined): string | null => {
  if (!bitsPerSecond) return null
  if (bitsPerSecond >= 1_000_000) return `${(bitsPerSecond / 1_000_000).toFixed(1)} Mbps`
  return `${Math.round(bitsPerSecond / 1000)} kbps`
}
