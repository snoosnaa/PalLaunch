# Changelog

All notable public changes to PalLaunch will be documented here. This project uses semantic versioning labels where practical, but remains pre-release until a release is explicitly published.

## [Unreleased]

### Added

- Beginner-oriented launcher UI for existing Palworld dedicated servers.
- Safe `PalWorldSettings.ini` editing with backups and preservation of unknown values.
- Configurable launch arguments, game/query ports, and server credentials.
- Local port-conflict checks and copyable public address display.
- On-demand player count and player list through the local REST API.
- Authenticated save and graceful shutdown controls with explicit emergency-stop handling.
- Crash-only automatic restart with delay, cancellation, and input locking while running.
- Guided SteamCMD update/validation workflow with pre-update backup.
- Steam Workshop, loose Pak, and UE4SS-aware mod management.
- Public-release documentation and repository hygiene.
- MIT licensing under copyright holder M. Tyler Spencer.

### Changed

- Removed machine-specific examples from public-facing documentation and regression fixtures.
- Release builds no longer produce PDB debug symbols for published packages.
- Public documentation now identifies PalLaunch by TyTech Games and describes its AI-generated implementation and limited, best-effort maintenance model.
- Public documentation now clarifies that the included Workshop, loose Pak, UE4SS detection, and related mod workflows have not yet been validated by the project owner on a live modded Palworld server.

### Security

- Local launcher configuration, saves, backups, logs, and mod content are excluded by the repository ignore rules.

## Release history

No final public release has been published yet.
