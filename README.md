# Sweeply 1.1

A free, offline storage cleaner for Windows 10 and 11 (64-bit). No accounts, ads, telemetry or premium features.

## Download

Open [Releases](https://github.com/boredteener/Sweeply/releases). When the Windows build passes its smoke tests, a portable EXE and ZIP will appear under Sweeply 1.1. Extract the ZIP before launching. The executable is unsigned; check the included SHA-256 checksums. This is a testing release, not a fully validated production cleaner.

## What's inside

- Quick, Deep and Extreme Clean: recognized aged caches, including Adobe, graphics drivers, browsers and game launchers. Extreme includes Windows servicing tools and large-file discovery.
- Drive analyzer and AppData explorer: drill down through accessible files by logical size, excluding reparse points and duplicate file identities.
- Smart Removal: select or drop a file/folder; review exact-name candidates across fixed drives, common app-data roots and registry installation records. No candidates are automatically selected. Association is not proof of ownership. Arbitrary files do not have a universal Windows dependency index.
- Installed applications: launch registered uninstallers, then inspect leftover candidates.
- Large files, read-only empty-folder finder and SHA-256 duplicate review.
- Recycle Bin or same-volume quarantine for manually reviewed files. Permanent deletion is restricted to known cache rules. Restore eligible quarantined files from History.
- Exclusions, light/dark theme, drive-space history, launch-time storage growth alerts, opt-in daily quick clean.
- Storage migration guidance using supported application settings (not automatic relocation).
- Optional per-user File Explorer context menu, enabled in Settings. Windows 11 may put it under Show more options. Keep the EXE in a stable location after enabling it or scheduling cleaning.

## Safety and limits

Close affected apps before cleaning. Start with a read-only scan and use disposable test files for Smart Removal. Back up personal data. Protected locations, exclusions, reparse points, hard-linked files, changed files and inaccessible files are skipped. Windows system servicing is handled by official tools, never by deleting WinSxS manually. File associations and orphan candidates are heuristic; review each path. No registry cleaning. Recycle/quarantine on the same drive may reclaim no free space until files are permanently removed. The history reports observed free-space differences, which can also reflect other running applications. Estimates are not guarantees.

Not implemented: automatic app-data migration, complete dependency/registry/service/shortcut/launcher-manifest tracing, live storage monitoring while closed, folder-wide removal of empty directories, native Windows 11 top-level shell extension, and comprehensive Windows UI and deletion stress testing. Windows update and old installation cleanup, restore points and recycle-bin emptying are delegated to Windows utilities. Smart Removal lists individual files rather than automatically removing an entire folder. A standard user scan cannot see all system files.

## Build

Requires .NET 8 SDK for development only. GitHub Actions builds the standalone Windows executable and runs filesystem smoke tests before uploading a testing release. End users do not need the SDK.

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Sweeply stores settings, history and snapshots in local AppData. No information is sent by the app.
