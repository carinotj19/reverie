# Reverie

A personal canvas for your Windows desktop.

Put a clock in the empty corner of your wallpaper, keep a focus timer on a second screen, or build a music player around your favorite photo. Reverie leaves your wallpaper in place and works with or without Wallpaper Engine.

![Canvas Studio editing an audio visualizer over Earthrise](images/studio.png)

## Try the preview

Look for **Reverie-v0.1.0-alpha-win-x64.zip** under [Releases](https://github.com/carinotj19/reverie/releases). If the preview isn't listed yet, you can build it below.

1. Extract the whole ZIP on Windows x64. Leave the Presets folder beside `Reverie.exe`.
2. Open `Reverie.exe`. Choose a display and drag a widget to move it. Drag a corner to resize it.
3. Try **Tape Club** from the preset menu. Start a song in a Windows media app to see its title and artist.
4. Click **Save scenes** to return to your desktop. Double-click the tray icon to edit again.

![Tape Club with a clock, waveform and track information](images/tape-club.png)

The screenshots use sample music data. The Studio preview shows [Earthrise by NASA / Bill Anders](https://commons.wikimedia.org/wiki/File:NASA-Apollo8-Dec24-Earthrise.jpg). The ZIP contains no wallpapers or character artwork.

| Shortcut | Action |
| --- | --- |
| Ctrl+Alt+Space | Open Canvas Studio |
| Ctrl+Alt+E | Toggle editing |
| F11 | Toggle fullscreen in Studio |
| Ctrl+S | Save scenes |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Esc | Leave fullscreen or preview, then cancel unsaved edits |

## What stays on your PC

There is no account, analytics service or automatic startup. The preview stores per-display scenes, backups, shortcut settings and copies of imported images in `%LOCALAPPDATA%\Reverie Preview\Canvas`. Exporting a scene copies images even from hidden layers. Check the export folder before sharing it.

The music player reads track details and cover art from Windows. It checks playback sessions and process names or app IDs to match the player to the Windows volume mixer. Volume controls can affect other tabs in the same browser. They are disabled if Reverie can't identify a single active session on the default output.

The visualizer and volume dial use Windows playback loopback. They can react to games, calls and notifications as well as music. They don't open the microphone, save audio or upload it. Hide all playback-reactive layers to stop analysis. For more motion at low listening levels, select the visualizer and raise **Sensitivity**.

## Build and check

On Windows x64 with the .NET 10 SDK, run this in PowerShell from a fresh checkout.

```powershell
.\Build-Preview.ps1
```

The script restores locked packages, checks advisories, publishes the self-contained app, then extracts the ZIP and runs core tests on it. Results go to `bin\preview`. For a repeat run, pass a new directory with `-Output`. The build needs access to NuGet. Normal desktop use works offline.

For a published release, compare the following hash with the accompanying `.sha256` file. The second command uses GitHub CLI to check build provenance when an attestation is available.

```powershell
Get-FileHash .\Reverie-v0.1.0-alpha-win-x64.zip -Algorithm SHA256
gh attestation verify .\Reverie-v0.1.0-alpha-win-x64.zip --repo carinotj19/reverie
```

See the [preview notes](RELEASE-NOTES.md) for limitations and removal instructions. The preview is unsigned.

## Feedback

[Open an issue](https://github.com/carinotj19/reverie/issues) with reproduction steps, display scaling and Windows version. Discuss substantial changes with iMilky before opening a pull request. For security concerns, see [SECURITY.md](SECURITY.md).

Maintained by **iMilky**. [GPL-3.0-only](LICENSE) · [Third-party notices](NOTICES.md)
