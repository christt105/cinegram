# Cinegram

Cinegram is a self-hosted platform that bridges a [Jellyfin](https://jellyfin.org/) media library with [Telegram](https://telegram.org/). It automates downloading movies and series from Telegram, processes and renames them to Jellyfin's naming convention, and can also back up existing Jellyfin files to Telegram.

![Preview of the web](./docs/preview.png)

It ships as a single container, so a full deployment is one `docker compose up`.

## Key Features

- **Bidirectional Media Transfer**: Download files from Telegram directly into your Jellyfin library, or back up existing Jellyfin media to Telegram.
- **Downloads Folder Import**: Watches a folder for new video files, identifies each one against TMDB and — once you confirm the guess from Telegram or the web — renames and moves it into the library. See [Importing from the downloads folder](#importing-from-the-downloads-folder).
- **Automatic Large File Handling**: Circumvents Telegram's 2 GB bot upload limit by splitting larger files into 1.95 GB multi-part archives using store-only `7z` compression, rejoining them automatically on download.
- **Metadata & Naming Standardization**: Integrates with TMDB to fetch metadata, posters, and standardize filenames/folder structures for Jellyfin.
- **Local Metadata for Non-Official Content**: Flag a season whose numbering doesn't match any online provider and Cinegram writes `.nfo` sidecars next to the files, so Jellyfin reads titles and plots from disk instead of reconciling them against an unrelated online entry. See [Local metadata](#local-metadata-for-non-official-content).
- **Multi-User Access Control**: Restricts bot commands and storage privileges to authorized Telegram user IDs.
- **Web UI & Bot Interface**: Manage imports, search your library, and monitor transfer queues via the Vue web dashboard or Telegram chat.

## Architecture

Cinegram is one .NET 8 service (`server/` in this repository) that also serves the web panel:

| Part        | Stack                          | Role                                                                                     |
| ----------- | ------------------------------ | ---------------------------------------------------------------------------------------- |
| Web panel   | Vue 3 + Vite + TypeScript      | Browse the library, manage download/upload queues, re-identify collections.              |
| API         | ASP.NET minimal APIs + EF Core | REST API under `/api`, the SQLite database and its migrations, TMDB metadata, filename parsing. |
| Worker      | WTelegramClient                | Download/upload queues, transfers over Telegram (MTProto), splits/joins with `7z`, reads metadata with `ffprobe`. |

```
User ─▶ Cinegram (.NET) ─▶ SQLite / TMDB
          │  /     web panel
          │  /api  REST API ─▶ Jellyfin (token kept on the server)
          └─▶ Telegram (MTProto)
          └─▶ Host disk (Jellyfin media)
```

The server code in `server/src` is grouped by feature, each folder holding its services, endpoints and helpers:

| Folder           | Contents                                                                                  |
| ---------------- | ----------------------------------------------------------------------------------------- |
| `Library`        | Movies, series, collections and files (the catalogue), identification, local file probing, maintenance endpoints. |
| `Transfers`      | Download and upload queues and the Telegram transfers behind them.                        |
| `Versions`       | Series versions per season and the download plan for a chosen version.                    |
| `Watch`          | The watched downloads folder: detection, Telegram confirmations and moving into the library. |
| `TelegramBot`    | Bot commands, callback queries and message handlers, plus the user-account client.        |
| `Jellyfin`       | Jellyfin API client, the web's read-only proxy and path translation.                     |
| `Tmdb`           | TMDB client and release-name parsing.                                                     |
| `Titles`         | The title page's API: title info from Jellyfin or TMDB, and which Jellyfin files already have a copy. |
| `Backups`        | Database backup and periodic Jellyfin backups.                                           |
| `MediaFiles`     | Naming and probing of video files on disk, shared by the features above.                  |
| `Data`           | EF Core context, entities and migrations.                                                 |
| `Infrastructure` | Logging, versioning and other cross-cutting helpers.                                      |

The worker authenticates as a Telegram **bot**, which caps file transfers at 2 GB; files larger than that are split into **1.95 GB** parts with `7z` (store-only) on upload and rejoined on download. Optionally it can also log in as a Telegram **user account**; if that account has Premium, parts go up to 3.9 GB — see [Telegram user account](#telegram-user-account-optional).

## Prerequisites

- Docker and Docker Compose.
- A running Jellyfin server and an API token.
- Telegram API credentials (`api_id` / `api_hash` from <https://my.telegram.org>) and a bot token from [@BotFather](https://t.me/BotFather).
- A [TMDB](https://www.themoviedb.org/settings/api) API key.

## Quick start

Cinegram runs from prebuilt images on the GitHub Container Registry, so a deployment needs only two files — no clone, no build.

> **Upgrading an existing deployment?** Check [MIGRATIONS.md](./MIGRATIONS.md) for breaking changes and the steps to apply them — most recently, v3.0.0 merged the three containers into one.

1. Create a directory and fetch the compose file and the environment template:
   ```bash
   mkdir cinegram && cd cinegram
   curl -O https://raw.githubusercontent.com/christt105/cinegram/main/docker-compose.yml
   curl -o .env https://raw.githubusercontent.com/christt105/cinegram/main/.env.example
   ```
2. Edit `.env` with your own values. In particular, point `MEDIA_ROOT` at the host directory containing your media library (bind-mounted whole into the container), and adjust `MOVIES_SUBDIR` / `SHOWS_SUBDIR` if Jellyfin's movies and shows folders aren't named `movies` / `shows` under it.
3. Start the stack:
   ```bash
   docker compose up -d
   ```
4. Open the web panel at `http://<host>:5173`.

Docker pulls the `ghcr.io/christt105/cinegram` image. To update later, run `docker compose pull && docker compose up -d`. Pin an exact release by setting `CINEGRAM_TAG=v1.2.0` in `.env`, or pin to a major line (e.g. `CINEGRAM_TAG=v1`) to get patch/minor updates automatically while staying clear of breaking changes across major versions — see [MIGRATIONS.md](./MIGRATIONS.md) before crossing one. Defaults to `latest`.

### Build from source

Contributors who want to run their own changes can build the image locally instead of pulling it:

```bash
git clone https://github.com/christt105/cinegram.git
cd cinegram
cp .env.example .env   # then edit
docker compose -f docker-compose.yml -f docker-compose.build.yml up -d --build
```

The database schema is owned by EF Core migrations in `server/src/Data/Migrations`, applied at startup. After changing an entity, add a migration with the pinned `dotnet-ef` tool:

```bash
cd server && dotnet tool restore
cd src && dotnet ef migrations add <Name> -o Data/Migrations
```

## Environment variables

All configuration lives in `.env` (see `.env.example` for the template).

| Variable                | Description                                                                                     |
| ----------------------- | ----------------------------------------------------------------------------------------------- |
| `JELLYFIN_URL`          | Base URL of your Jellyfin server (e.g. `http://your-jellyfin-host:8096`). Reached from the container, not the browser: the web reads Jellyfin through Cinegram's `/api/jellyfin` proxy. Also used to identify series it moves and for the startup path check (see [Path mapping](#path-mapping)). |
| `JELLYFIN_TOKEN`        | Jellyfin API token. It stays on the server: the `/api/jellyfin` proxy adds it to the web's read requests. Also used to force the TMDB id of a confirmed series and for the startup path check. Without it the web shows no Jellyfin items, the bot relies on the id tag in the folder name alone, and the path check is skipped. |
| `TELEGRAM_API_ID`       | Telegram `api_id` from <https://my.telegram.org>.                                               |
| `TELEGRAM_API_HASH`     | Telegram `api_hash` from <https://my.telegram.org>.                                             |
| `TELEGRAM_BOT_TOKEN`    | Bot token from [@BotFather](https://t.me/BotFather).                                             |
| `TELEGRAM_AUTH_USER_ID` | Telegram user ID allowed to command the bot. Accepts a comma-separated list to authorize several users (e.g. `123,456`); the first ID is the owner whose chat stores the media. |
| `TMDB_API_KEY`          | TMDB API key used for metadata lookups.                                                          |
| `TMDB_CONTENT_LANGUAGE` | Language for titles and overviews (e.g. `en-US`, `es-ES`, `fr-FR`).                              |
| `MEDIA_ROOT`            | Host path for the media root, bind-mounted whole into the container at `/data/media` so moves between its subfolders stay on one filesystem. |
| `MOVIES_SUBDIR`         | Subdirectory of `MEDIA_ROOT` holding the movies library (defaults `movies`), exposed at `/data/media/${MOVIES_SUBDIR}`. |
| `SHOWS_SUBDIR`          | Subdirectory of `MEDIA_ROOT` holding the shows library (defaults `shows`), exposed at `/data/media/${SHOWS_SUBDIR}`. |
| `DOWNLOADS_SUBDIR`      | Subdirectory of `MEDIA_ROOT` watched by the downloads-import `FileSystemWatcher` (defaults `downloads`), exposed at `/data/media/${DOWNLOADS_SUBDIR}` via `DOWNLOADS_DIR`. |
| `TEMP_DIR`              | Optional container path for transfer scratch space: downloaded parts and their extraction, upload parts and Jellyfin backup archives (defaults `/data/temp`, inside the appdata volume). Point it inside `/data/media` (e.g. `/data/media/temp`) to keep that space on the media disk; the finished video then reaches the library with a rename instead of a copy, since both sit under the same mount. |
| `JELLYFIN_PATH_MAP`     | Maps the paths Jellyfin reports onto the container's own paths, as `jellyfin_path:container_path` pairs separated by commas. Only needed when Jellyfin sees the library under different paths than the host — see [Path mapping](#path-mapping). |
| `DOWNLOAD_SPACE_RESERVE_GB` | Optional free space (GB) to keep on `TEMP_DIR`. While a task is being extracted and moved, the next one only starts downloading when the temp folder has room for it (twice its size), for the task being finished and for this reserve. Defaults to 20. |
| `UPLOAD_SPLIT_LIMIT_MB` | Optional override for the part size used when splitting large files. Defaults to 1950 (bot API), or 3900 when a Premium user account session is active. |
| `JELLYFIN_APPDATA_ROOT` | Host path to Jellyfin's own appdata directory, bind-mounted read-only into the container at `/data/jellyfin-appdata`. Only needed for periodic backups — see [Jellyfin backups](#jellyfin-backups). |
| `JELLYFIN_BACKUP_DIR`   | Enables periodic Jellyfin backups when set, to the path holding Jellyfin's state inside the container (normally `/data/jellyfin-appdata`, matching `JELLYFIN_APPDATA_ROOT`). Unset by default, backups off. |
| `JELLYFIN_BACKUP_SUBDIRS` | Comma-separated subdirectories of `JELLYFIN_BACKUP_DIR` to archive (defaults `config,data,plugins`); blank archives the whole directory. |
| `JELLYFIN_BACKUP_INTERVAL_HOURS` | How often to back up, in hours (defaults `168`, i.e. weekly; minimum `1`). |
| `JELLYFIN_BACKUP_CHAT_ID` | Telegram chat backups are sent to (defaults to the owner's chat, the first id in `TELEGRAM_AUTH_USER_ID`). |
| `JELLYFIN_BACKUP_RETAIN` | How many of the most recent backups to keep in the chat; older ones are deleted as new ones land (defaults `4`). `0` or negative keeps every backup ever sent. |
| `DATABASE_BACKUP_DIR`   | Enables periodic backups of Cinegram's own state when set, to a directory inside the container that must already exist (for example one under `/data/media`). Unset by default, backups off. See [Database backups](#database-backups). |
| `DATABASE_BACKUP_INTERVAL_HOURS` | How often to back up, in hours (defaults `24`; minimum `1`). |
| `DATABASE_BACKUP_RETAIN` | How many backup sets to keep in `DATABASE_BACKUP_DIR`; older ones are deleted as new ones land (defaults `14`). `0` or negative keeps every set. |
| `PUID` / `PGID`         | User/group IDs the container runs as, so they can write to the host media directories (defaults `1000:1000`). |
| `WEB_PORT`              | Host port for the web panel (defaults `5173`). Change it if the port is already in use.          |
| `ALLOWED_HOSTS`         | Host names the web panel and API answer to, besides IP addresses and `localhost`, which always work. Comma-separated; `*.example.com` covers a domain and its subdomains, `*` turns the check off. Set it when you open Cinegram by name (e.g. `nas.lan` or a Tailscale MagicDNS name). |
| `CINEGRAM_TAG`          | Image tag to deploy (defaults `latest`; pin to an exact release like `v1.2.0`, to a major line like `v1` to auto-track its patches/minors, or to `pr-18` to try a pull request). |

## Path mapping

When you back up media from Jellyfin to Telegram, Jellyfin hands Cinegram the path of the file **as Jellyfin sees it**. Cinegram then has to open that file through its own bind mount (`/data/media/${MOVIES_SUBDIR}` and `/data/media/${SHOWS_SUBDIR}`).

If Jellyfin runs directly on the host, or in a container that mounts the library at the same paths as the host, nothing to do: the `MEDIA_ROOT`/`MOVIES_SUBDIR`/`SHOWS_SUBDIR` prefixes already match what Jellyfin reports.

If Jellyfin runs in its own container with different mount points, they don't match and uploads fail with `Local file or directory not found`. Set `JELLYFIN_PATH_MAP` to bridge the two views. For a Jellyfin that mounts the library at `/media/library/movies` and `/media/library/shows`:

```bash
JELLYFIN_PATH_MAP=/media/library/movies:/data/media/movies,/media/library/shows:/data/media/shows
```

Each entry is `path_as_jellyfin_reports_it:path_inside_the_container`, and the right-hand side is one of the container's two library subdirectories. Entries are tried in order, before falling back to `MEDIA_ROOT`/`MOVIES_SUBDIR`/`SHOWS_SUBDIR`. To find the left-hand side, look at any item's path in Jellyfin (Administration → the item → the file path), or read it off the `Translated path:` line in `docker compose logs cinegram` after a failed upload.

You don't have to wait for a failed upload to find out whether the mapping is right. At startup Cinegram asks Jellyfin where its movie and show libraries live, translates each location the same way an upload would, and logs the outcome:

```bash
docker compose logs cinegram | grep "library path check"
```

A healthy deployment reports `Jellyfin library path check: 2/2 locations resolve inside Cinegram`. Anything else prints one warning per library naming the reported path, what it translated to and the `JELLYFIN_PATH_MAP` entry that would fix it. Libraries of other kinds (music, photos) are not checked, since Cinegram never reads from them. The check needs `JELLYFIN_URL` and `JELLYFIN_TOKEN` to be set; without them, or if Jellyfin is unreachable, it logs a warning saying so and the worker starts as usual.

## Jellyfin backups

Cinegram can periodically archive Jellyfin's own state, not the media library, and send it through the bot so a copy lives somewhere other than the machine running Jellyfin. Off by default; set `JELLYFIN_BACKUP_DIR` to turn it on.

1. Bind-mount Jellyfin's appdata directory into the container by setting `JELLYFIN_APPDATA_ROOT` to its host path, then point `JELLYFIN_BACKUP_DIR` at `/data/jellyfin-appdata` to match. See `.env.example`.
2. By default only `config`, `data` and `plugins` are archived (`JELLYFIN_BACKUP_SUBDIRS`). `metadata` is left out: it holds posters, fanart and `.nfo` files Jellyfin re-fetches from TMDB/TheTVDB on demand, and can dwarf everything else. Add it to `JELLYFIN_BACKUP_SUBDIRS`, or blank the variable, to back up the whole directory anyway.
3. The archive is a gzipped tar, built and sent without ever touching the media library or leaving a copy on disk afterwards.
4. A container that has never backed up runs one right away; one restarting mid-interval waits out the remainder instead of backing up on every boot, tracked in `appdata/jellyfin-backup-last-run`.
5. Only the most recent `JELLYFIN_BACKUP_RETAIN` backups (default `4`) are kept in the chat: sending a new one deletes the oldest beyond that count, so a backup left running for years doesn't fill the chat history. Set it to `0` or a negative number to keep every backup ever sent instead.

## Database backups

Cinegram can periodically copy its own state to a directory, so a broken disk or a bad migration does not cost the library. Off by default; set `DATABASE_BACKUP_DIR` to turn it on. Nothing is ever sent to Telegram.

1. Point `DATABASE_BACKUP_DIR` at a directory inside the container that already exists, normally on another disk mounted under `/data/media`. A missing directory is reported as a failed run instead of being created, so an unmounted disk does not silently fill the container.
2. Each run writes one set, a directory named `cinegram-YYYYMMDD-HHMMSS` (UTC), holding:
   - `database.db`: a consistent snapshot of the main database taken with `VACUUM INTO`, safe while Cinegram is running.
   - `bot.sqlite`: the bot's own state, copied through the SQLite backup API on a separate connection. Skipped when the bot has never run.
   - `user_client.session`: the account session, when there is one. It is a credential: the set and every file in it are readable by the container user only (`0700`/`0600`).
3. The set is built in a hidden `.cinegram-YYYYMMDD-HHMMSS.tmp` directory next to it and renamed into place only once complete, so a crash never leaves a partial set behind; leftovers from an interrupted run are removed on the next one.
4. Only the most recent `DATABASE_BACKUP_RETAIN` sets (default `14`) are kept. Retention only ever deletes directories whose name matches that exact pattern; anything else in the folder is left alone.
5. Like the Jellyfin backup, a container that has never backed up runs one right away, and one restarting mid-interval waits out the remainder, tracked in `appdata/database-backup-last-run`.
6. Every run is logged with a `[DatabaseBackup]` tag. `GET /api/health` lists the `DatabaseBackup` loop and the latest outcome under `database_backup`, and a failed run shows up in its `warnings` (without making the container unhealthy).

To restore, stop the container, copy `database.db` (and `bot.sqlite` / `user_client.session` if needed) from a set into `appdata/db/` and `appdata/`, removing any stale `database.db-wal` / `database.db-shm`, and start it again.

## Importing from the downloads folder

Cinegram watches `MEDIA_ROOT/${DOWNLOADS_SUBDIR}` recursively and imports whatever video files appear in it, without you having to name anything by hand:

1. **Detection.** A new video file is only picked up once its size has stopped growing, so a file still being written isn't imported half-finished. Renames and deletions are followed too, including a whole folder renamed at once.
2. **Identification.** Cinegram parses the filename and looks it up on TMDB, producing a guess: media type, title, year, and season/episode for a series, each with a confidence.
3. **Confirmation.** The bot sends you a Telegram message with the guess and two buttons, **Confirm** and **Correct**. The same file also shows up in the web panel's Downloads section, which additionally does batch actions over several files at once. Correcting means giving the right TMDB id (and season/episode), from either interface.
4. **Move.** On confirmation the file is renamed to Jellyfin's convention and moved into the movies or shows subdirectory. Because the library and the downloads folder are subfolders of the same `MEDIA_ROOT` bind mount, this is a rename on one filesystem rather than a copy.

If the guesses are wrong across the board — TMDB was unreachable when the files were detected, say — `/reidentify` re-runs the identification for every file still unresolved.

The folder watcher can occasionally stop seeing new files while the bot keeps running, so Cinegram also sweeps the folder against the database every 15 minutes. To force it right away, use `/rescan` in Telegram or the **Scan folder** button in the web panel's Downloads section (which may take a few seconds per new file while it checks the size has stopped growing).

A file removed from disk before you action it is marked as such instead of leaving a dead button behind, and one that was already moved is never re-imported.

## Local metadata for non-official content

Some series are numbered in a way no online provider recognises: fan edits, re-cuts, compilations, anything whose episode order doesn't match TheTVDB or TMDB. Jellyfin would keep trying to reconcile those files against an unrelated online entry and mislabel them.

Mark such a season as **Local metadata (non-official)** in the web panel (series detail → the season's checkbox) and Cinegram stops relying on the online entry for it: as each episode is downloaded from Telegram, it writes Kodi/Jellyfin-compatible `.nfo` sidecars — `tvshow.nfo` at the series root, `season.nfo` in the season folder, and one `.nfo` per episode file. Episode titles become editable per episode in that same view, and what you type is what ends up in the sidecar and, therefore, in Jellyfin.

## Series versions and downloads

A season often holds the same episodes more than once: a 1080p and a 4K release, a dubbed and a subtitled one. Cinegram groups the collections of each season (specials included) into **versions**:

- Collections with the same quality, codec, audio languages and subtitle languages (compared in lowercase, trimmed, language lists sorted) form one automatic version.
- A collection with `notes` belongs to the version named by those notes instead, so a version can be named, merged or split by hand.
- A season pack (a collection attached to the season rather than an episode) is a version of its own.
- Inside a version, two collections of the same episode with the same name are duplicates, and only the most recent is downloaded. With different names they are parts (e.g. "Part 1" and "Part 2") and all of them are downloaded.
- A version is labelled with its notes, or else its quality and codec ("Unknown quality" when there is none), with the audio languages added when two versions would otherwise read the same. Versions are listed with the one covering most episodes first, then the higher resolution.

| Endpoint | Purpose |
| --- | --- |
| `GET /api/series/{id}/versions` | Per season: its episode numbers in the catalogue and its versions, each with `key`, `label`, `manual`, `kind` (`episodes` or `pack`), quality, codec, languages, covered `episodes`, `size_bytes` (duplicates left out), `collection_ids`, `duplicate_ids`, `duplicate_count` and per-collection details. |
| `POST /api/series/{id}/seasons/{n}/versions/rename` | Body `{"key": "...", "label": "..."}`. Writes the label as `notes` on every collection of the version; an empty label clears them, back to automatic grouping. Answers the season's versions. |
| `PATCH /api/collections/{id}` | Moves one collection to another version by setting its `notes` to that version's label (or to `null` to return it to its automatic version). |
| `GET /api/series/{id}/download-plan` | Read-only plan. `season=N&version=KEY` plans one season; without `season` it plans the whole series, with `version_N=KEY` choosing season N's version and the first version of each season otherwise. `fill_gaps` (default `true`) takes episodes the chosen version lacks from the next version that has them; with `false` they are listed in `skipped_gaps`. Each season lists the `collections` to queue, `size_bytes`, `already_on_disk` and `already_queued` collection ids (left out), `filled_gaps` (episode and version) and `duplicates_skipped`, with totals for the series. Season packs never fill gaps. |
| `POST /api/downloads/enqueue/series/{id}/season/{n}` | Without a body, queues every collection of the season, as before. With `{"version": "KEY", "fill_gaps": true}` (both optional) it queues what the plan above takes and answers `message`, `enqueued`, `enqueued_ids` and the `plan`. |
| `POST /api/downloads/enqueue/series/{id}` | Same for the whole series, with `{"versions": {"2": "KEY"}, "fill_gaps": true}`. Without a body, queues every collection of the series, as before. |

## Service ports

The container listens on `8080`, published on the host as `${WEB_PORT:-5173}`. It serves the web panel at `/` and the API at `/api`, so that one port is all the browser needs. Change `WEB_PORT` in `.env` if it clashes with something else on the host, then run `docker compose up -d`.

For local development of the web, `npm run dev` in `web/` starts Vite with hot reload and proxies `/api` to `http://localhost:8080`, or to `CINEGRAM_URL` when set.

## Health

`GET /api/health` reports the Telegram bot, the account session and every background loop (downloads, uploads, the downloads folder watcher, watch resume, the task queue, the Telegram and account heartbeats and the Jellyfin backup). Every minute each heartbeat asks Telegram for its own user, a request that needs an authorized session, once through the bot and once through the account. It answers `503` when the bot failed to start, is still starting after 5 minutes, Telegram has not answered the bot's or the account's heartbeat for 3 minutes, or a loop crashed or stopped, and the container's `HEALTHCHECK` turns `unhealthy` with it. A bot left off on purpose (no `TELEGRAM_*` variables) or an account without a working session are only warnings, so the web stays healthy. The same report is shown under **System → Health**, and the sidebar turns it into a short verdict.

The bot's startup retries what fails (connecting, recovering the transfers a restart cut off) with a pause that doubles from 5 seconds up to 5 minutes, so a network that is down at boot only delays it; meanwhile the report carries what it is retrying as a warning. Only a bot token or api id that Telegram rejects stops it for good. The "Bot started" greeting is sent last and a failure to deliver it (the owner never opened the bot, or blocked it) is only logged. An account session that breaks while running (Telegram stops authorizing it, or it misses two heartbeats in a row) is resumed again from the saved file, retried with a growing pause while it stays down; meanwhile transfers go through the bot, and an upload the account fails halfway is redone through the bot, cut at the bot's part size.

`GET /api/status` returns the counters the web's navigation polls every 15 seconds: watched files still pending in the downloads folder, downloads and uploads split into running, queued and failed, collections matched to nothing, and a Jellyfin check (an authenticated `System/Info` request with the server's token, cached for 30 seconds).

## Title pages

In the web panel every movie and series has a single page at `/title/movie/<tmdbId>` or `/title/tv/<tmdbId>`, whichever list it is opened from: the title's info and status, then its versions in Jellyfin (with whether each file has a copy on Telegram) and on Telegram (`#jellyfin` and `#telegram` jump to each). The older `/item/...` and `/jellyfin/...` addresses redirect there, and still show their own page for a title without a TMDB id.

`GET /api/titles/{movie|tv}/{tmdbId}` returns everything the web's title page shows about a movie or series in one snake_case payload: title (and original title when it differs), year, release or first air date, runtime in minutes (a typical episode for a series), certification, genres, rating and vote count, tagline, overview, directors (movies) or creators (series), the first 8 cast members with their photo, studios (movies) or networks (series), backdrop and poster URLs, and season and episode counts for a series (specials left out). When Jellyfin has an item with that TMDB id the data comes from Jellyfin, so edits made there show up, and its images go through the `/api/jellyfin` proxy; otherwise it comes from TMDB in `TMDB_CONTENT_LANGUAGE`, with the certification of that language's region (`es-ES` gives Spain) or else the United States. `source` says which (`jellyfin` or `tmdb`), `jellyfin_id` is set when the title is in Jellyfin, and `movie_id` / `series_id` when it is in the catalogue. A catalogue title without an overview is given the one returned. Jellyfin details are cached for 10 minutes and TMDB details for 24 hours, 500 titles each; the Jellyfin movie and series lists used to find the item are cached for 5 minutes. It answers `404` when neither Jellyfin nor TMDB knows the id, and `502` when the title is not in Jellyfin and TMDB cannot be reached.

`POST /api/titles/{movie|tv}/{tmdbId}/uploaded` takes the title's Jellyfin files as `[{"name": "...", "size": 123}]` (size optional; for a series, every episode file) and returns the same list with `uploaded: true` for each file that already has a copy on Telegram under that TMDB title: the same file name and size, or the first 7z volume (`<name>.zip.001`) of a file that was split on upload. This is the check uploads use to skip files that are already stored. Each file also gets `size_match: true` when a Telegram file of the same size but another name is stored under the same title (typically the same file renamed when it was downloaded); it is only a hint for the title page and never counts as uploaded.

Each file may also carry its `path` as Jellyfin reports it and, for an episode, its `season` and `episode`, and every answer says which catalogue collection the file pairs with (`collection_id`, or `null`) and by which rule (`match`), from the most certain to the least: `path` (the collection's `local_path` is the Jellyfin path translated through `JELLYFIN_PATH_MAP`, compared with normalized slashes and Unicode), `name` (the upload rule above), `size_episode` (a single-file collection of the same movie, or of the same season and episode, whose file has exactly the same size) or `size_title` (only `size_match`; never paired). A collection pairs with at most one file per request. The title page shows a paired file and collection as one version.

`GET /api/titles/{movie|tv}/{tmdbId}/relink` is a dry run that looks, for every collection of the title whose `local_path` is missing on disk or not set, for a Jellyfin file of the same title (the same season and episode for a series, any version for a movie) that exists, has exactly the size of the collection's only file and no other collection links to. It answers `{"changed": [...], "unresolved": [...], "applied": false}`: each change has the collection, `old_path` and `new_path`; each unresolved collection a `reason` (`multiple_files`, `ambiguous` when several files fit or several collections want the same file, `already_linked` or `no_match`). A collection without a `local_path` is only listed as unresolved when it is ambiguous. `POST` to the same URL recomputes the plan and writes the new paths. Only the `local_path` column changes; no file is touched. It answers `404` when Jellyfin is not configured or does not have the title, and `502` when Jellyfin cannot be reached.

Collections in the catalogue payloads carry `local_exists`, true only when `local_path` is a file on disk. In `GET /api/series/{id}/versions` a collection is `on_disk` only when its file exists, and `local_missing` when it has a `local_path` with nothing there; download plans and season or series enqueues only leave out collections whose file exists.

## Security

Cinegram has **no built-in authentication** on the web panel or its API: anyone who can reach `WEB_PORT` can browse and modify the library, and read your Jellyfin library through the `/api/jellyfin` proxy (read-only, limited to the six requests the web makes: users, items, an item's poster, one item, a show's seasons and its episodes). Only the Telegram bot is access-controlled (via `TELEGRAM_AUTH_USER_ID`), and it only answers in private chats. Do **not** expose `WEB_PORT` directly to the internet. Keep them on your LAN and reach them through a VPN, or put them behind a reverse proxy that adds authentication and TLS.

Without a login, Cinegram still refuses what a malicious web page open in a browser on your LAN could try:
- A request that changes something (anything but `GET`) gets `403` when the browser marks it as coming from another site (`Sec-Fetch-Site`, or an `Origin` that is not the host). curl and scripts, which send neither header, are not affected.
- A request for a host name that is not an IP address, `localhost` or listed in `ALLOWED_HOSTS` gets `400`, so a site cannot reach the API by pointing its own domain at your server.

File and folder names that come from outside are not trusted either: a Telegram file name is reduced to its last path component, the quality and version suffix cannot add or leave a folder in the final name, an upload only reads from inside a mapped Jellyfin library, "Delete local copy" only deletes video files inside the library, and `local_path` can no longer be set through the API. `7z` and `ffprobe` receive each argument separately, and `ffprobe` is killed after two minutes. The account session file is kept at mode `0600`.

## Forwarding does not copy the file

Most files end up in Cinegram by being forwarded to the bot from another chat, group, or channel, rather than uploaded fresh. Telegram forwarding does not copy the underlying blob: it only points a new message at the same one the original sender uploaded. Two consequences follow from that:

- **You don't own most of what you "have".** A forwarded file stays tied to whoever originally uploaded it. The underlying blob can be removed by Telegram for a variety of reasons (copyright claims among them) on public groups and channels, and it is not documented (or safe to assume) what happens to a private pointer when that happens. Re-uploading a file through Cinegram is the only way to make it independent, since that creates a genuinely new blob.
- **Hiding the sender when forwarding makes this worse, not better.** It does not change how the file is stored, it only deletes the one piece of information (`fwd_from`) that would tell you what the file depends on. Forward normally.

Every `file` row stores `document_id` (Telegram's identifier for the underlying blob, identical across every forward of it) and, when the upload was a forward, `fwd_from_type` / `fwd_from_id` / `fwd_from_name` / `fwd_from_hidden` (who it came from). These are populated automatically for uploads; rows from older versions that never recorded them show up as of unknown origin. `GET /api/maintenance/forward-sources` summarizes files and bytes by source, flagging public channels and chats, so you can see how much of your archive depends on channels or chats you don't control.

## Bot commands

Once the containers are up, control the worker from Telegram (as the user in `TELEGRAM_AUTH_USER_ID`):

| Command                    | Description                                                 |
| -------------------------- | ----------------------------------------------------------- |
| `/start`, `/help`          | Welcome message and list of available commands.             |
| `/add [search query]`      | Search TMDB and add a movie or series to the database.      |
| `/import`                  | Import local Jellyfin media into Telegram and the database. |
| `/search <query>`          | Search the local library (accent-insensitive).              |
| `/movies`, `/series`       | List all registered movies / series.                        |
| `/movie <id\|tmdbid-id>`   | Show a movie's details.                                      |
| `/serie <series-id>`       | Show a series' details.                                      |
| `/orphans`                 | List collections still missing TMDB identification.         |
| `/queue`                   | Show active upload and download transfers.                  |
| `/reidentify`              | Re-run TMDB identification for every unresolved watched file. |
| `/rescan`                  | Scan the downloads folder for files the watcher missed.     |
| `/auth`                    | Show whether a Telegram user account session is active.     |
| `/backup`                  | Send a backup of the database.                              |
| `/version`                 | Show the bot version.                                       |

## Telegram user account (optional)

Transfers run over the bot API by default, which caps each part at 1.95 GB. If you also log in with a personal Telegram account, Cinegram uses it for uploads and downloads instead; with Telegram Premium the part size goes up to 3.9 GB, which means fewer `7z` parts per file and faster transfers.

Files are stored in the chat between you and the bot either way, and every one of them is recorded under the bot's own message id. The account's id for the same message is kept alongside it purely as a shortcut, so an expired or deleted session only costs speed: downloads fall back to the bot and the archive stays readable.

The login has to be done **from a terminal on the server**, not from the Telegram chat. Telegram's anti-scam protection invalidates any login code that its servers see your account send in a message, so a code typed into the bot is rejected with *"Incomplete login attempt … the code was shared by your account previously"*.

1. From the directory where the stack runs (the one holding your `.env`):
   ```bash
   docker compose run --rm -it cinegram auth
   ```
2. Enter the phone number, then the verification code Telegram sends you, and the two-factor cloud password if the account has one.
3. Restart the worker so it picks up the new session:
   ```bash
   docker compose restart cinegram
   ```
4. Check it from Telegram with `/auth`.

The session is written to `./appdata/user_client.session` and reused on every start, so this is a one-off. Run the same command again to re-authenticate — the current session is only replaced once the new login succeeds. Deleting that file reverts the worker to the bot API limits.

## Data & Persistence

All persistent application state is stored on the host under `./appdata`, mounted at `/data`:
- `./appdata/db`: the SQLite database (`database.db`, WAL mode) with library metadata, task queues and media indexes. Cinegram creates it on first start and applies its schema migrations on every start.
- `./appdata` itself: Telegram session state (`bot.sqlite`, and `user_client.session` if a user account is configured), Jellyfin backup bookkeeping and the transfer temp folder.

Make sure to back up the `./appdata` directory when migrating servers or updating containers.

## System dependencies

Cinegram shells out to `7z` (from `p7zip-full`) for multipart split/join and to `ffprobe` (from `ffmpeg`) for technical metadata. Both are installed inside the Docker image, so no extra host setup is required when running with Docker Compose. If you run it outside Docker, make sure `7z` and `ffprobe` are on your `PATH`.

## Troubleshooting

- **Permission errors writing to media folders**: Ensure `PUID` and `PGID` in `.env` match the Linux user/group that owns `MEDIA_ROOT`.
- **Uploads to Telegram fail with `Local file or directory not found`**: Jellyfin reports the file under a path the container cannot resolve. Set `JELLYFIN_PATH_MAP` — see [Path mapping](#path-mapping). The startup log says whether the mapping resolves, so check it there first: `docker compose logs cinegram | grep "library path check"`.
- **`JELLYFIN_PATH_MAP` changes seem to have no effect**: the container keeps the environment it was created with, so editing `.env` is not enough. Recreate it with `docker compose up -d` and confirm the new value took with the startup path check above.
- **"Incomplete login attempt" from Telegram when authenticating a user account**: the verification code was typed into a Telegram chat, which invalidates it. Log in from the server terminal instead — see [Telegram user account](#telegram-user-account-optional).
- **`.env` changes (Jellyfin URL or token, ports) not taking effect**: same cause, recreate the container with `docker compose up -d`.

## Disclaimer

Cinegram is an open-source tool built for personal media management and self-hosted server administration. It does not host, stream, or distribute copyright-protected material. Users are solely responsible for ensuring that their deployment and file transfers comply with applicable local laws, copyright regulations, and the Terms of Service of external services (such as Telegram and TMDB).

## Attribution

This product uses the TMDB API but is not endorsed or certified by TMDB.

## Support

If you find Cinegram useful and want to support its development, you can buy me a coffee!

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/christt105)

## Contributing

Contributions, bug reports, and feature requests are welcome. Feel free to open an issue or submit a pull request.

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.
