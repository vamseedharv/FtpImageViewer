# FTP Image Viewer

A Windows desktop app (WPF, .NET 8, Fluent UI via [WPF-UI](https://github.com/lepoco/wpfui))
that connects to an FTP/FTPS server, manages multiple saved connections, browses
folders like a file manager, and previews/manages images with a full-screen viewer.

## Features

- **Connection manager**: connect via plain FTP or FTPS (explicit TLS), anonymous
  or credentialed. Every named connection is saved to
  `%AppData%\FtpImageViewer\connections.json` for one-click reconnect. Passwords
  can be stored in **Windows Credential Manager** (opt-in per connection via
  "save password securely") instead of the JSON file. Edit or delete saved
  connections from the list.
- **Browse**: a real file-manager view — Up/Refresh, a clickable breadcrumb path,
  a search/filter box, sort by name/date/size/type, and four view modes (List
  with detail columns, Small icons, Large icons, Thumbnail grid with real image
  thumbnails). Multi-select mode adds a batch action bar for downloading or
  deleting several items at once. Every row can be starred as a favorite. The
  status bar shows the item count and an FTPS lock indicator.
- **Favorites**: two sections — favorite folders (drag to reorder) and favorite
  images (thumbnail grid) — saved to `%AppData%\FtpImageViewer\favorites.json`.
  Opening one reconnects (if needed) and jumps straight there.
- **Image viewer**: full-screen with a filmstrip of the folder's images down the
  side, smooth crossfade transitions, zoom in/out + fit-to-window/actual-size,
  rotate, rename/delete (with a "confirm before delete" Settings toggle), a
  collapsible file-info panel (dimensions, size, modified date, camera make/model
  where available, path), and a compare/split-view mode to view two images
  side by side. Copy to clipboard or save the original file to your Pictures
  folder from the bottom bar.
- **Slideshow**: auto-advance on a configurable interval, play/pause. Manually
  navigating with the arrow keys while it's running doesn't stop it — it just
  resets the countdown, so it stays "in sync" with what you're looking at.
- **Any image format**: JPEG, PNG, GIF, BMP, WEBP, ICO, TIFF, HEIC and more,
  decoded via SkiaSharp so WPF's own format limitations don't apply. EXIF
  orientation is corrected automatically, so portrait phone photos stored
  sideways display upright.
- **Settings**: Dark/Light theme toggle, default view mode, default slideshow
  interval, "remember passwords by default", "confirm before delete", and a
  "clear all saved connections" action.
- **Notifications**: connect/copy/save/delete results surface as toast
  notifications (not just a status-bar line), so they're never hidden behind
  the full-screen viewer.

## Requirements

- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build/run
  from source (a published build is self-contained — see below)

## Build & run

```bash
cd src/FtpImageViewer
dotnet run
```

Or build the whole solution:

```bash
dotnet build
```

## Publish a standalone build

```bash
cd src/FtpImageViewer
dotnet publish -c Release -r win-x64 --self-contained true
```

The output is a folder at `bin/Release/net8.0-windows/win-x64/publish/` —
copy the **whole folder** anywhere and run `FtpImageViewer.exe` from inside it;
no .NET install needed on the target machine.

**Do not add `-p:PublishSingleFile=true`.** WPF's native interop DLLs don't
resolve correctly when bundled into a single file — the app builds fine but
crashes on launch with a `DllNotFoundException` inside `SetWindowLongPtrWndProc`
(a known WPF + PublishSingleFile incompatibility, not specific to this app).
Ship it as a folder instead.

## Usage

1. Fill in the connect form (or click a saved connection card to reconnect).
   **Anonymous login** is checked by default; uncheck it for a username/password.
   Give it a **Connection name** to save it, and check **save password securely**
   to store the password in Windows Credential Manager rather than on disk.
2. Click **Connect**. The root folder listing loads automatically.
3. Use the toolbar to search, sort, switch view modes, or turn on multi-select
   for batch download/delete. Click the star icon on any row to favorite it.
4. Double-click a folder to browse into it, or an image to open the viewer.
5. In the viewer: **←/→** to move between images, **Esc** to close. Use the
   toolbar for zoom/rotate/compare/info/rename/delete, the bottom bar for
   favorite/copy/save-to-Pictures, and the filmstrip or **Slideshow** control
   to navigate or auto-play.
6. Switch to **Favorites** to jump back to any starred folder or image, or
   **Settings** for theme, defaults, and connection management.

### Connecting to a router-attached USB drive (media server use case)

Many home routers (TP-Link, ASUS, Netgear, etc.) expose an attached USB drive over
plain FTP on port 21, often anonymously or with the router's admin credentials —
check your router's USB/FTP sharing settings for the exact host, port, and login.
If the root listing looks empty, it usually just means that folder has no
subfolders/images directly in it — browse into the drive's actual folder (e.g. the
USB partition name) to find your photos. Note that most embedded router FTP
daemons support only a handful of simultaneous connections — if another program
(e.g. a mapped network drive in File Explorer) is already connected, this app's
connection attempt may time out until that other connection is closed.

## Project layout

```
src/FtpImageViewer/
  Models/       FtpEntry, ConnectionProfile, FavoriteItem, AppSettings, PathSegment
  Services/     FtpImageService (FluentFTP client — connect/list/download/delete/rename),
                ImageDecodeService (SkiaSharp decode + EXIF rotation + thumbnails),
                ConnectionStore/FavoritesStore/AppSettingsStore (JSON persistence),
                SecretProtector (legacy DPAPI password fallback),
                CredentialManagerService (Windows Credential Manager P/Invoke)
  ViewModels/   MainViewModel, split into partial classes: Connections, Browsing
                (sort/filter/view modes/multi-select/thumbnails), Viewer (zoom/rotate/
                rename/delete/EXIF panel/compare/filmstrip/slideshow), Favorites, Settings
  Converters/   XAML value converters
  MainWindow.*  Fluent UI (WPF-UI) layout — connection manager, browse, favorites,
                settings, full-screen viewer overlay, crossfade animation, drag-reorder,
                keyboard handling
```

All `_ftpService` calls are serialized through a single gate (`WithFtpGateAsync`)
in `MainViewModel` — FTP's control connection can't handle two commands at once
(e.g. a background thumbnail download racing a folder navigation), so every
operation, regardless of which feature triggered it, runs one at a time.

Built with [WPF-UI](https://github.com/lepoco/wpfui) (Fluent design system for WPF),
[FluentFTP](https://github.com/robinrodricks/FluentFTP) (FTP/FTPS client),
[SkiaSharp](https://github.com/mono/SkiaSharp) (broad image format decoding + EXIF),
and [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MVVM helpers).
