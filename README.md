# BookDB

Source code and releases for a book database application.

The purpose is specifically to allow me, and any other users, to continue to maintain book data from the **Readerware Books** application — which is no longer maintained since the developer passed.

## Getting started

 - Download the application (Microsoft Store / WinGet / Github Releases)
 - Decide on the collections you want (Lookups | Collections)
 - Import Readerware backups into your collections (File | Import ...)
 - Or, but this depends on the availability of the JRE and HSQLDB from a Readerware 4 installation on your platform, import from a Readerware database.

### Installing from the Microsoft Store (Windows)

Install [BookDB from the Microsoft Store](https://apps.microsoft.com/detail/9MZHP1JPZT8H). It brings everything it
needs, adds BookDB to the Start menu and a shortcut to the desktop, and is updated through the Microsoft Store. The
Store version needs **Windows 11**; on Windows 10, use winget or a zip file from the release page.

A Store install opens the same library and settings as a winget or zip install, so you can move between them. Its
desktop shortcut is named `BookDB.lnk`, the name **Settings → Application access** gives the shortcut it makes in the
winget and zip builds: installing from the Store replaces that shortcut, and uninstalling the Store app removes it.
To get it back, use **Settings → Application access** in the winget or zip build again.

In a Store install, the companion always uses port 7443, which the Store package opens in the Windows firewall.

### Installing and starting via winget (Windows)

```powershell
winget install cadwal.BookDB
```

The winget package is a portable install, so no Start Menu entry is created. To start the
application, open a **new** terminal (winget adds the install folder to your user `PATH`, and
already-open terminals don't see the update) and run:

```powershell
BookDB.Desktop
```

Once the application is running, open **Settings → Application access** to create Start Menu
and desktop shortcuts, so future launches don't need the terminal.

### Installing the companion app (Android)

The companion is an **APK on the release page**, not a Play Store listing:
`BookDB-Companion-vX.Y.Z.apk` under [Releases](https://github.com/cadwal/BookDB/releases). Download it on the
phone or tablet and open it; Android will ask once for permission to install apps from that source. It needs
**Android 8.0 or later**.

The companion does nothing on its own — it talks only to your own computer, over your own network. Turn it on
in **Settings → Companion** on the desktop, then pair the device from **Tools → Maintenance → Devices**; the
desktop's Help has a **Companion** topic covering pairing and firewalls.

> Keep the app updated from the same source. Android ties an installed app to the key it was signed with, so
> an APK from anywhere else cannot update this one.

## What it does

With this application you can maintain a book database. It supports:

- ISBN-based cataloguing via metadata sources
- Print support
- Statistics and searching
- **Import from a Readerware Books backup** — preserving all data from the final version
- **An Android companion app** for cataloguing away from the desk: scan a book's barcode, photograph its
  covers, and send the batch to your computer over your own network — plus a read-only browse of the library
  while you are on that network

The application uses a **SQLite3 database** by default, so tooling exists in almost any programming language on almost any platform to let you use the data in any form you like. Optionally, it can keep the library on a **PostgreSQL, MySQL or MariaDB server** instead, so the same catalog is reachable from more than one machine — SQLite stays the default and needs no setup, and you can move the library between them in any direction. The servers need **PostgreSQL 12**, **MySQL 8.0** or **MariaDB 10.6** or later.

## What it does not do

- A standalone mobile app — the companion is a companion: it holds no library of its own and needs your
  computer to be reachable for anything but scanning
- No cloud, no account, no sync service — the companion talks to your computer directly, over your own network
- No telemetry, analytics, or "phone-home" in BookDB itself — the companion photographs covers with
  Google's document scanner, which may report its usage to Google; see [Privacy](PRIVACY.md)

Compared to Readerware, the metadata sources supported are limited.

## Translations

Translations are available for a small set of languages. None of them especially good, I assume.

## Contributions

PRs, comments, and feature ideas are welcome — but the amount of time and effort available is limited. The core goal was to let me keep maintaining my own database.

### Building from source

The .NET SDK named in `global.json` builds and tests the solution: `dotnet build BookDB.slnx`, `dotnet test BookDB.slnx`.
Publishing the desktop app and building the Android app also need [PowerShell 7](https://aka.ms/powershell) (`pwsh`)
on the `PATH`: it writes the third-party notices each package carries. The Android app is not in the solution and
needs the SDK's Android workload.

## Platform notes

As a Windows user, the backup import has been tested against what the Windows version of Readerware generated. It should work with other platforms since Readerware was a Java application, but this has not been verified. Also the import from database is only tested on Windows.

The macOS version is of the "it builds, ship it" variety — I do not have a Mac to test with.

The companion app is Android only. It is built to work on tablets as well as phones, but it has been tested
on rather few devices.

### A separate set of files, for testing

BookDB keeps everything for one user in a single folder — settings, the default library, logs, and the
companion's certificates and paired devices. For testing, it can be started with `--data-dir <path>` (or
with `BOOKDB_DATA_DIR` set) to use another folder instead, including its own single-instance lock, so two
copies can run side by side without seeing each other — a development build next to the installed app, or
a scratch library to try something on. It is a command-line option for testing, not a feature: there is no
way to choose the folder from inside BookDB. A folder it cannot create or write to stops startup with a
message rather than falling back to the usual one. If you turn the companion on in both copies, give them
different ports.

## Privacy

BookDB runs entirely on your machine, has no telemetry, and collects nothing about
you. It only reaches the internet when you look up a book or cover, and for a weekly check
for a new version, which you can turn off and a Microsoft Store install does not make.
The companion photographs covers with Google's document scanner, from Google Play services, which may
report to Google how it was used; save a book by its ISBN alone to avoid it.
Full details: [Privacy Policy](PRIVACY.md).

---

[Behind the scenes](BACKSTORY.md)
