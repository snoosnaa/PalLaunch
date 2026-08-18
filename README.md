# PalLaunch by TyTech Games

PalLaunch is a beginner-friendly Windows launcher and management UI for an existing Palworld dedicated server. It keeps the server in its current location, exposes startup and world settings, assists with safe saves and shutdowns, and provides guided support for Steam Workshop and manually installed mods.

> **Project status:** pre-release / release candidate. The current build is not a final 1.0 release. Back up your server before testing it.

PalLaunch is an independent, unofficial community project. It is not affiliated with, endorsed by, or supported by Pocketpair, Inc. Palworld and related names and marks belong to their respective owners.

## Features

- Select an existing folder containing `PalServer.exe`; worlds and characters remain in place.
- Edit the server name, join password, administrator password, game port, Steam query port, and documented startup switches.
- Detect locally occupied game/query ports before launch.
- Edit `PalWorldSettings.ini` through a searchable settings window while preserving unrecognized values.
- Back up settings and write through a temporary file before replacement.
- Save, view connected players, and request a safe shutdown through Palworld's local REST API.
- Restart after a crash with a visible delay and cancellation; intentional exits do not restart.
- Review and apply dedicated-server updates with SteamCMD after creating a backup.
- Includes mod-management tools for Steam Workshop server mods and loose `.pak` imports, plus UE4SS detection; these workflows are less extensively live-tested than the core server-management features.
- Display and copy the public server address while the server is running.
- Avoid recurring metrics polling; player data refreshes only when requested.

## Requirements

- Windows x64.
- The Microsoft .NET 10 Desktop Runtime (x64) for a framework-dependent build.
- An installed Palworld dedicated server. PalLaunch does not include Palworld server files, SteamCMD, mods, or UE4SS.
- SteamCMD is optional and is only needed for the guided dedicated-server update workflow.

The current framework-dependent release candidate requires the Microsoft .NET 10 Desktop Runtime (x64). A self-contained Windows x64 release candidate, which bundles the required runtime components, is also being evaluated. Final public packaging has not yet been selected.

## Use with an existing server

1. Tell players the server will stop, use Palworld's `/Save` administrator command, stop the old server process, and make a separate backup of the complete `Pal/Saved` folder.
2. Close any batch file, scheduled task, service, or watchdog that could start a second copy of the server.
3. Copy the full PalLaunch published folder to the server computer and run `PalLaunch.exe`.
4. Choose the folder that directly contains `PalServer.exe`, for example `D:\GameServers\Palworld`.
5. Verify the values loaded from `Pal/Saved/Config/WindowsServer/PalWorldSettings.ini`. Server name, join password, and administrator password are imported when present; you do not need to retype them unless you want to change them.
6. Confirm the game port and Steam query port. Query port `27015` is the normal default, but each local game server needs its own unused UDP port.
7. Leave mods unchanged for the first launch. Start the server and confirm the existing world, characters, guilds, and bases appear.

PalLaunch uses the selected installation in place. It does not import, convert, relocate, or create a replacement world.

## Safe controls and player status

The Save world, player status, and Stop safely controls require these values in `PalWorldSettings.ini`:

```ini
AdminPassword="use-a-strong-private-password"
RESTAPIEnabled=True
RESTAPIPort=8212
```

Restart PalServer after changing these values. Keep the REST API on a trusted local network and do not forward its port through the router. The administrator password is different from the password players use to join.

Before a planned shutdown, refresh the player count or use Stop safely. PalLaunch attempts a save, sends a shutdown warning, and does not describe the operation as successful unless the server confirms it. If the REST API is unavailable, the UI explains the problem and treats force-stop as a separate emergency action.

## World settings and backups

Open **Edit world settings** while the server is stopped. PalLaunch combines the current INI values with options found in the installed `DefaultPalWorldSettings.ini`; values it does not recognize are retained. Saving creates a timestamped backup and replaces the INI only after writing a temporary file.

Do not treat launcher backups as the only backup of a production server. Periodically copy the complete `Pal/Saved` folder to separate storage.

## Mods

> **Mod-management status:** PalLaunch includes tools for Steam Workshop server mods, loose `.pak` imports, and UE4SS detection. These features have not yet been validated by the project owner in a live modded Palworld server environment. Use them cautiously, keep complete backups, and follow each mod author's current dedicated-server compatibility and installation instructions.

First prove that the unmodded existing server launches correctly. Then add one mod at a time, read the mod author's dedicated-server and client requirements, and test before adding another.

Steam Workshop server mods are managed through Palworld's `Mods/Workshop` directory and `Mods/PalModSettings.ini`. PalLaunch can compare installed mod metadata with an accessible Steam Workshop cache and back up a server copy before applying an update. If the Steam client is on another computer, copy or share the relevant Workshop cache and select it in the UI.

Loose `.pak` files can be imported into the server's mod Paks folder. Some mods require UE4SS or matching client-side installation. UE4SS and native mods are version-sensitive; PalLaunch detects them but does not choose or download an arbitrary build. Follow the individual mod author's current instructions after every game update.

## Updating the server

Use **Open Update Center** while PalServer is stopped. Updates are never installed silently. Select `steamcmd.exe`, create a backup, and review the SteamCMD output before launching. Validation can replace modified game files, so re-check UE4SS and native mods afterward.

## Build and test from source

The repository currently has no solution file. Build the main project directly:

```powershell
dotnet build .\PalLaunch\PalLaunch.csproj --configfile .\PalLaunch\NuGet.Config
dotnet run --project .\PalLaunchRegression\PalLaunchRegression.csproj --configfile .\PalLaunch\NuGet.Config
dotnet publish .\PalLaunch\PalLaunch.csproj -c Release --self-contained false --configfile .\PalLaunch\NuGet.Config -o .\publish\PalLaunch
```

Release publish output intentionally excludes PDB debug symbols. The app has no external NuGet package references; it uses the Windows desktop framework included with the selected .NET SDK/runtime.

## Privacy and security

Launcher configuration may contain server and administrator passwords. Do not commit local configuration, server saves, logs, backups, or mod folders. See [SECURITY.md](SECURITY.md) for responsible reporting guidance.

## Development disclosure

PalLaunch's application code was generated by AI coding tools under human direction. The project owner defined requirements and performed testing, review, and release management.

## Maintenance and bug reports

PalLaunch is maintained on a limited, best-effort basis. Updates may be released occasionally, but continued development, compatibility updates, bug fixes, response times, and long-term support are not guaranteed.

Public bug reports may be submitted through GitHub Issues once the public repository is available. Reports are reviewed on a best-effort basis; responses and fixes are not guaranteed. Do not include passwords, administrator credentials, public IP addresses, save data, player data, or other sensitive information.

## License

PalLaunch is free and open source under the [MIT License](LICENSE). Copyright (c) 2026 M. Tyler Spencer.

## Support

PalLaunch is free and open source. If you find it useful and want to support future free TyTech Games projects, optional support is available through [Ko-fi](https://ko-fi.com/tytechgames).

Donations do not purchase support, guaranteed updates, priority fixes, or any additional software rights beyond the MIT License.
