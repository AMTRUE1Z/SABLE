# Sable

Windows desktop agent. This repository is the source. Published builds live in [Releases](https://github.com/AMTRUE1Z/SABLE/releases).

## Layout

- `Sable.exe` is the app.
- `SableUpdater.exe` replaces `Sable.exe` after it exits.
- `Sable-Setup.exe` is the first install. Put `Sable-win-x64.zip` next to it. Setup unpacks both programs into `%LOCALAPPDATA%\Sable\app\`.
- Profile data stays beside that folder: `config.json`, `context.db`, `logs\`, and `models\`.

## Release asset

A release tag such as `v0.1.0` should include a zip named `Sable-win-x64.zip` with `Sable.exe` and `SableUpdater.exe` at the top level. Stable releases are normal releases. Preview releases are marked prerelease.
