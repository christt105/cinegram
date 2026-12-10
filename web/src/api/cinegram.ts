import { ref } from 'vue';
import { apiUrl } from '../config';

export interface TelegramFile {
  id: number;
  message_id: number;
  filename: string;
  filesize: number;
  mime_type: string | null;
  created_at: string;
  collection_id: number;
}

export interface TelegramCollection {
  id: number;
  name: string | null;
  movie_id: number | null;
  episode_id: number | null;
  season_id: number | null;
  files: TelegramFile[];
  quality: string | null;
  codec: string | null;
  audio_languages: string | null;
  subtitle_languages: string | null;
  tags: string | null;
  notes: string | null;
  technical_metadata: string | null;
  local_path: string | null;
  /** Whether `local_path` is a file on disk; false when it has none. */
  local_exists?: boolean;
}

export interface CatalogMovie {
  id: number;
  tmdb_id: number | null;
  title: string | null;
  poster_path: string | null;
  collections: TelegramCollection[];
  release_year: number | null;
  overview: string | null;
  tags: string | null;
  notes: string | null;
  created_at: string;
}

export interface CatalogEpisode {
  id: number;
  episode_number: number;
  title: string | null;
  collections: TelegramCollection[];
}

export interface CatalogSeason {
  id: number;
  season_number: number;
  local_metadata: boolean;
  episodes: CatalogEpisode[];
  collections: TelegramCollection[];
}

export interface CatalogSeries {
  id: number;
  tmdb_id: number | null;
  tvdb_id: number | null;
  manual_title: string | null;
  poster_path: string | null;
  overview: string | null;
  release_year: number | null;
  seasons: CatalogSeason[];
  created_at: string;
}

export type CatalogItem = CatalogMovie | CatalogSeries;

/** How many episodes of one Jellyfin series have a copy on Telegram (`GET /coverage/series`). */
export interface SeriesCoverage {
  jellyfin_id: string;
  name: string;
  tmdb_id: number | null;
  series_id: number | null;
  episodes_total: number;
  episodes_backed: number;
  /** Codes (SxxEyy) of the first missing episodes; the list is capped, the counts are not. */
  missing: string[];
}

export async function fetchSeriesCoverage(): Promise<SeriesCoverage[]> {
  const res = await fetch(`${apiUrl}/coverage/series`);
  if (!res.ok) throw new Error(`Episode coverage unavailable (${res.status})`);
  return res.json();
}

/** The fields of an upload task the catalogue needs to tell which titles are being uploaded. */
export interface QueuedUpload {
  id: number;
  jellyfin_id: string;
  tmdb_id: number | null;
  media_type: string;
  status: string;
}

export async function fetchUploadQueue(): Promise<UploadTaskRow[]> {
  const res = await fetch(`${apiUrl}/uploads/queue`);
  if (!res.ok) throw new Error(`Upload queue unavailable (${res.status})`);
  return res.json();
}

/** `language` is the ISO 639-1 code of the poster's text, null for a poster without text. */
export interface TmdbPoster {
  file_path: string;
  language: string | null;
}

export interface TmdbPosters {
  original_language: string | null;
  posters: TmdbPoster[];
}

export interface SeriesMatchPlan {
  matches: { collection_id: number; path: string; season: number; episode: number }[];
  skips: { season: number; episode: number; reason: string }[];
}

export type WatchedFileStatus =
  | 'pending'
  | 'notified'
  | 'confirmed'
  | 'corrected'
  | 'moved'
  | 'removed'
  | 'error';

export interface WatchedFile {
  id: number;
  path: string;
  filename: string;
  filesize: number;
  first_seen_at: string;
  guess_media_type?: 'movie' | 'tv' | null;
  guess_tmdb_id?: number | null;
  guess_title?: string | null;
  guess_year?: number | null;
  guess_season?: number | null;
  guess_episode?: number | null;
  confidence: number;
  guess_source?: string | null;
  status: WatchedFileStatus;
  notified_at?: string | null;
  moved_path?: string | null;
  error_message?: string | null;
}

export interface WatchedFileResolution {
  id: number;
  path: string;
  filename: string;
  tmdb_id: number;
  media_type: string;
  title: string;
  year?: number | null;
  season?: number | null;
  episode?: number | null;
  status: string;
}

export async function listWatchedFiles(status?: WatchedFileStatus): Promise<WatchedFile[]> {
  const url = status ? `${apiUrl}/watch?status=${status}` : `${apiUrl}/watch`;
  const res = await fetch(url);
  if (!res.ok) {
    throw new Error(`Failed to list watched files: ${res.statusText}`);
  }
  return res.json();
}

export async function confirmWatchedFile(
  id: number,
  tmdbId: number,
  season?: number | null,
  episode?: number | null,
  mediaType?: 'movie' | 'tv' | null
): Promise<WatchedFileResolution> {
  const res = await fetch(`${apiUrl}/watch/${id}/confirm`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ tmdb_id: tmdbId, season, episode, media_type: mediaType ?? undefined })
  });
  if (!res.ok) {
    throw new Error(`Failed to confirm watched file ${id}: ${res.statusText}`);
  }
  return res.json();
}

export interface MetadataVocabulary {
  qualities: string[];
  codecs: string[];
  languages: Record<string, string>;
}

export async function fetchMetadataVocabulary(): Promise<MetadataVocabulary> {
  const res = await fetch(`${apiUrl}/collections/vocabulary`);
  if (!res.ok) {
    throw new Error(`Failed to fetch metadata vocabulary: ${res.statusText}`);
  }
  return res.json();
}

export async function reidentifyWatchedFiles(): Promise<WatchedFile[]> {
  const res = await fetch(`${apiUrl}/watch/reidentify`, { method: 'POST' });
  if (!res.ok) {
    throw new Error(`Failed to re-identify watched files: ${res.statusText}`);
  }
  return res.json();
}

export async function correctWatchedFile(
  id: number,
  tmdbId: number,
  season?: number | null,
  episode?: number | null,
  mediaType?: 'movie' | 'tv' | null
): Promise<WatchedFileResolution> {
  const res = await fetch(`${apiUrl}/watch/${id}/correct`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ tmdb_id: tmdbId, season, episode, media_type: mediaType ?? undefined })
  });
  if (!res.ok) {
    throw new Error(`Failed to correct watched file ${id}: ${res.statusText}`);
  }
  return res.json();
}

export function useCatalog() {
  const telegramMovies = ref<CatalogMovie[]>([]);
  const telegramSeries = ref<CatalogSeries[]>([]);
  const loading = ref(false);
  const error = ref<string | null>(null);

  const fetchTelegramMovies = async () => {
    loading.value = true;
    error.value = null;
    try {
      const res = await fetch(`${apiUrl}/movies`);
      if (!res.ok) {
        throw new Error(`Error: ${res.statusText}`);
      }
      telegramMovies.value = await res.json();
    } catch (e: any) {
      console.error(e);
      error.value = e.message || 'Failed to fetch movies from Cinegram';
    } finally {
      loading.value = false;
    }
  };

  const fetchTelegramSeries = async () => {
    loading.value = true;
    error.value = null;
    try {
      const res = await fetch(`${apiUrl}/series`);
      if (!res.ok) {
        throw new Error(`Error: ${res.statusText}`);
      }
      telegramSeries.value = await res.json();
    } catch (e: any) {
      console.error(e);
      error.value = e.message || 'Failed to fetch series from Cinegram';
    } finally {
      loading.value = false;
    }
  };

  return {
    telegramMovies,
    telegramSeries,
    loading,
    error,
    fetchTelegramMovies,
    fetchTelegramSeries
  };
}

export type HealthVerdict = 'ok' | 'starting' | 'disabled' | 'unhealthy';
export type BotState = 'starting' | 'ready' | 'failed' | 'disabled';
export type AccountSession = 'not_checked' | 'restored' | 'missing' | 'failed';
export type LoopState = 'waiting' | 'running' | 'done' | 'skipped' | 'stopped' | 'crashed';

export interface HealthReport {
  status: HealthVerdict;
  healthy: boolean;
  problems: string[];
  warnings: string[];
  bot: { state: BotState; problem: string | null; since: string; last_answer: string | null; answering: boolean | null };
  account: { session: AccountSession; premium: boolean; problem: string | null; last_answer: string | null; answering: boolean | null } | null;
  loops: { name: string; state: LoopState; problem: string | null; since: string }[];
}

/** Answers 503 with the same report when something is wrong, so only a missing body is an error. */
export async function fetchHealth(): Promise<HealthReport> {
  const res = await fetch(`${apiUrl}/health`);
  if (!res.ok && res.status !== 503) throw new Error(`Health check failed (${res.status})`);
  return res.json();
}

export interface QueueCounts {
  running: number;
  queued: number;
  failed: number;
}

export interface JellyfinConnection {
  configured: boolean;
  reachable: boolean;
  authenticated: boolean;
  error: string | null;
}

export interface StatusReport {
  watched_pending: number;
  downloads: QueueCounts;
  uploads: QueueCounts;
  orphans: number;
  jellyfin: JellyfinConnection;
}

/** The navigation's counters and a Jellyfin check the server caches for 30 seconds. */
export async function fetchStatus(): Promise<StatusReport> {
  const res = await fetch(`${apiUrl}/status`);
  if (!res.ok) throw new Error(`Status failed (${res.status})`);
  return res.json();
}

export type DownloadPhase = 'downloading' | 'extracting' | 'moving';

/** What a running download is doing right now; held in memory by the server, so it is lost on restart. */
export interface DownloadLive {
  phase: DownloadPhase;
  /** The part being fetched, from 1. */
  part: number;
  part_count: number;
  bytes_done: number;
  bytes_total: number;
  /** Smoothed over the last few seconds; 0 until it can be measured. */
  bytes_per_second: number;
  eta_seconds: number | null;
  /** Only while extracting. */
  extract_percent: number | null;
}

/** A download task as `/downloads/queue` and `/tasks/downloads` list it. */
export interface DownloadTaskRow {
  id: number;
  collection_id: number;
  name_suffix: string | null;
  title: string;
  version: string | null;
  status: string;
  progress: number;
  error_message: string | null;
  created_at: string;
  completed_at: string | null;
  /** Null unless the download is running (and always null in the history). */
  live?: DownloadLive | null;
  size_bytes: number | null;
  /** 1 for the next download to run among pending and downloading ones; null otherwise. */
  queue_position: number | null;
  media_type: 'movie' | 'episode' | 'season' | null;
  movie_id: number | null;
  series_id: number | null;
  season_number: number | null;
  episode_number: number | null;
  /** The TMDB id of the movie or series, for its title page. */
  tmdb_id: number | null;
  title_media_type: 'movie' | 'tv' | null;
}

/** An upload task as `/uploads/queue` and `/tasks/uploads` list it. */
export interface UploadTaskRow extends QueuedUpload {
  path: string;
  title: string;
  year: number | null;
  progress: number;
  error_message: string | null;
  created_at: string;
  completed_at: string | null;
  size_bytes: number | null;
  queue_position: number | null;
  /** The Jellyfin item to open: the series for a season or episode when the server could tell. */
  jellyfin_link_id: string;
  series_title: string | null;
}

async function getJson<T>(path: string, what: string): Promise<T> {
  const res = await fetch(`${apiUrl}${path}`);
  if (!res.ok) throw new Error(`${what} unavailable (${res.status})`);
  return res.json();
}

export const fetchDownloadQueue = () => getJson<DownloadTaskRow[]>('/downloads/queue', 'Download queue');
export const fetchDownloadHistory = () => getJson<DownloadTaskRow[]>('/tasks/downloads', 'Download history');
export const fetchUploadHistory = () => getJson<UploadTaskRow[]>('/tasks/uploads', 'Upload history');

export interface ClearedTasks {
  cleared_downloads: number;
  cleared_uploads: number;
}

/** Deletes every completed download and upload task; failed ones stay. */
export async function clearCompletedTasks(): Promise<ClearedTasks> {
  const res = await fetch(`${apiUrl}/tasks/completed`, { method: 'DELETE' });
  if (!res.ok) throw new Error(`Clearing completed tasks failed (${res.status})`);
  return res.json();
}

export type TransferDirection = 'download' | 'upload';

/** Cancels (deletes) a task, stopping it if it is running. */
export async function cancelTransfer(direction: TransferDirection, id: number): Promise<void> {
  const res = await fetch(`${apiUrl}/${direction}s/${id}`, { method: 'DELETE' });
  if (!res.ok) throw new Error(`Cancel failed (${res.status})`);
}

export async function retryTransfer(direction: TransferDirection, id: number): Promise<void> {
  const res = await fetch(`${apiUrl}/${direction}s/${id}/retry`, { method: 'POST' });
  if (!res.ok) throw new Error(`Retry failed (${res.status})`);
}

/** Where the catalogue's files were forwarded from, with their count and total size. */
export interface ForwardSource {
  type: 'channel' | 'user' | 'unknown' | string;
  source_id: string | null;
  name: string;
  files: number;
  size: number;
  public: boolean;
}

export const fetchForwardSources = async () =>
  (await getJson<{ sources: ForwardSource[] }>('/maintenance/forward-sources', 'Forward sources')).sources;

/** The database file, as `GET /maintenance/backup` downloads it. */
export const databaseBackupUrl = `${apiUrl}/maintenance/backup`;
