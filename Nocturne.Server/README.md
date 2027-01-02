# Nocturne Music Server

Private catalog API and audio-file storage for tracks that Nocturne is authorized to distribute offline.

## What it does

- Stores audio files and a JSON catalog in a persistent data directory.
- Exposes searchable metadata at `GET /api/catalog?query=...`.
- Serves authorized files with HTTP byte-range support at `GET /api/tracks/{id}/download`.
- Restricts upload and deletion to an admin key sent in `X-Nocturne-Admin-Key`.
- Requires a declared license, rights holder and explicit rights confirmation for every uploaded track.
- Does not scrape, copy or proxy audio from YouTube, Yandex Music, SoundCloud, Jamendo or other streaming services.

## Run with Docker Compose

1. Copy `.env.example` to `.env` and set a long random `NOCTURNE_ADMIN_KEY`.
2. From this directory run `docker compose up -d --build`.
3. Put the service behind HTTPS before connecting mobile clients.
4. Keep the `nocturne-data` volume backed up. Never commit audio files, admin keys or user data to Git.

## Upload a track

Send a multipart form to `POST /api/admin/tracks` with header `X-Nocturne-Admin-Key` and fields:

- `title`, `artist`, optional `album`
- `license` (for example, the exact Creative Commons license identifier or written permission description)
- `rightsHolder`
- `permissionReference` (license URL or written permission reference)
- `rightsConfirmed=true`
- `file` (MP3, M4A, AAC, OGG, Opus, FLAC or WAV; up to 100 MB)

Only upload recordings for which the operator has verified the rights to store and distribute the audio file for offline listening. A source's public stream URL or an artist's download toggle is not, by itself, proof that a third-party app may re-host the recording.

## API

- `GET /health`
- `GET /api/catalog?query=...`
- `GET /api/tracks/{id}/download` (supports range requests)
- `POST /api/admin/tracks`
- `DELETE /api/admin/tracks/{id}`

The server is intentionally not publicly deployed by this repository. Choose a hosting provider, configure HTTPS and secrets, then set the server URL in the Android client.
