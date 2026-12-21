# Reverie v0.1.0-alpha

First developer preview for Windows x64, by iMilky.

Extract the entire ZIP to a folder you can write to and run `Reverie.exe`. The ZIP includes the .NET desktop runtime. No installer or elevation is needed. The executable is unsigned. If Windows blocks the download, verify the source and checksum before deciding whether to run it.

Try **Listening** with a track playing or **Quiet Hours** for a minimal clock. Save scenes to return to the desktop. Double-click the tray icon to reopen Studio. Use **Recover windows** in the tray menu if a display change leaves a window out of reach.

## Things to know

- The visualizer and audio dial analyze the default playback output, including audio from other apps. Audio samples stay in memory. The music player uses Windows media sessions. Volume and mute affect the matched application, which may include multiple browser tabs.
- Some players expose limited controls or small cover images. If playback analysis stops after a device change, hide and show the audio layers.
- Wallpaper previews are still images. Monitor changes, mixed scaling and Explorer restarts need more testing. Clock offsets are fixed and running timers reset when you quit.
- Scenes, backups, shortcuts and copies of imported artwork live in `%LOCALAPPDATA%\Reverie Preview\Canvas`. Exports can contain hidden images. Check the folder before sharing.
- To uninstall, exit from the tray and delete the extracted folder. Keep the preview data folder if you want to retain your layouts.

Report issues with the steps to reproduce, your Windows version and display scaling. Please remove personal details from screenshots and scene exports.
