# Nocturne Music — Yandex Music Worker

This Worker keeps the Yandex OAuth token on the server. Never add the token to this repository, the Android project, or an APK.

## Deploy

1. Sign in to Cloudflare: https://dash.cloudflare.com/
2. Open Workers & Pages and create a Worker named `nocturne-yandex-api`.
3. Deploy the contents of this folder (or paste `src/index.js` into the Worker editor).
4. Open Worker Settings → Variables and Secrets → Add → Secret.
5. Set the secret name to `YANDEX_TOKEN` and paste the Yandex Music OAuth token as its value.
6. Save, then copy the Worker URL, such as `https://nocturne-yandex-api.<your-subdomain>.workers.dev`.

## Endpoint

`GET /search?text=<song-or-artist>` returns normalized metadata: title, artist, cover and Yandex Music link. The app opens the official Yandex Music app/site. This Worker does not extract, proxy, or download audio.

## Security

- Keep the OAuth token only in Cloudflare Worker Secrets.
- This is an unofficial Yandex Music API endpoint; availability and response shape can change.
- Before public release, configure Cloudflare rate limiting / abuse protection for `/search`.
- This is not an official Yandex partner integration.
