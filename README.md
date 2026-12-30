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
