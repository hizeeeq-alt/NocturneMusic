# Nocturne Music

Native Android music player built with C# and .NET MAUI.

## Current features
- Import audio files using Android's file picker.
- Copy selected tracks into app storage for offline playback.
- Persist the local library between launches.
- Play HTTP(S) audio streams.
- Dark Nocturne interface.

## Build
The repository includes `codemagic.yaml` for building a signed Android APK with Codemagic and `.github/workflows/android-apk.yml` for GitHub Actions.

Codemagic artifacts are configured at `artifacts/*.apk`.


## Nocturne offline catalog server

The `Nocturne.Server` folder contains a separate ASP.NET Core API and Docker Compose deployment. It stores only audio files that the operator is authorized to redistribute for offline listening. The Android app can search this catalog and download its tracks into the device's local library.

See [Nocturne.Server/README.md](Nocturne.Server/README.md) for deployment and API details. The server is not hosted by GitHub and needs a persistent-volume host with HTTPS before it can be used by the app.
