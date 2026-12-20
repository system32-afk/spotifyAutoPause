# Spotify Auto Pause

A small Windows tray app that **automatically pauses Spotify when the apps you choose start playing sound**, and resumes it when they go quiet.

Watch a YouTube video in your browser? Spotify pauses. Join a Discord call? Spotify keeps playing, because you left Discord switched off. You pick which apps count.

<img width="440" height="572" alt="image" src="https://github.com/user-attachments/assets/f62cb75f-badd-46cb-8329-baa5a4940a42" />


## Features

- Lists every app that currently has an audio session, with its real icon and a live "Playing sound" / "Silent" status.
- A switch per app decides whether that app can pause Spotify.
- Resumes Spotify only if the app paused it, so a track you paused yourself stays paused.
- Remembers your choices between runs. Common browsers (Edge, Chrome, Firefox, Brave, Opera, Vivaldi) start switched on, and everything else starts off.
- Minimizes or closes to the system tray and keeps working in the background.
- Optional "Start with Windows" switch.
- Single instance: launching it a second time brings up the existing window.

## Requirements

- Windows 10 version 2004 (build 19041) or newer, or Windows 11
- Spotify desktop app

## Install

Download the latest installer from the [Releases](../../releases) page, run `SpotifyAutoPause-Setup-x.y.z.exe`, and follow the wizard. It installs per user, so no admin rights are needed.

> The installer is not code-signed, so Windows SmartScreen may show a "Windows protected your PC" warning. Click **More info → Run anyway**.

## Usage

1. Start Spotify and Spotify Auto Pause.
2. Play something in an app (for example, your browser). It appears in the list.
3. Switch **on** the apps that should pause Spotify. Leave the others off.
4. Close or minimize the window. The app keeps running in the tray.
   - Double-click the tray icon, or launch the app again, to reopen the window.
   - Right-click the tray icon and choose **Exit** to quit.

Your choices are saved automatically.

## How it works

Every second the app:

1. Reads all audio sessions on the default playback device (via [NAudio](https://github.com/naudio/NAudio) / WASAPI) and checks each app's peak audio level to see whether it is actually making sound.
2. Finds Spotify's media session through the Windows media transport controls (`GlobalSystemMediaTransportControlsSession`).
3. If a switched-on app is playing while Spotify is playing, it pauses Spotify and remembers that it did so.
4. When no switched-on app is playing any more, it resumes Spotify, but only if it was the one that paused it.

Using real audio levels instead of media-session status is what lets it ignore things like voice calls, which don't report as media.

## Where settings are stored

| What | Where |
| --- | --- |
| App choices | `%AppData%\spotifyAutoPause\settings.json` |
| Start with Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (value `SpotifyAutoPause`) |

To reset everything to defaults, exit the app and delete `settings.json`.

## Build from source
 
**Prerequisites**
 
- Visual Studio with the **.NET desktop development** workload, or the .NET 10 SDK
- Windows SDK **10.0.19041.0** (Visual Studio Installer → Individual components → *Windows 10 SDK (10.0.19041.0)*)
 
**Run**
 
```
git clone https://github.com/<your-username>/spotifyAutoPause.git
cd spotifyAutoPause
dotnet run --project spotifyAutoPause
```
 
Or open the solution in Visual Studio and press **F5**.
 
> In Debug builds the close button quits the app. In Release builds it hides the window to the tray.
 
**Publish a standalone build**
 
```
dotnet publish spotifyAutoPause -c Release
```
 
The output is a self-contained single-file `.exe`, so end users do not need .NET installed.
 
**Build the installer**
 
1. Install [Inno Setup](https://jrsoftware.org/isinfo.php).
2. Open `installer/SpotifyAutoPause.iss`, check that `PublishDir` points at your publish folder, and press **Compile**.
3. The installer is written to `installer/Output/`.
 
## Project structure
 
```
spotifyAutoPause/
├── Program.cs               Entry point, single-instance handling
├── MainForm.cs              Window, tray icon, app list, settings
├── ToggleSwitch.cs          Custom animated on/off switch control
└── Services/
    ├── AudioService.cs      Reads per-app audio activity (NAudio)
    └── SpotifyService.cs    Pauses/resumes Spotify (Windows media controls)
installer/
└── SpotifyAutoPause.iss     Inno Setup script
```
 
## Troubleshooting
 
**An app isn't in the list.**
Apps only appear once they have an audio session, which usually means after they have played sound once. Saved apps stay in the list afterwards.
 
**Spotify doesn't pause.**
Make sure Spotify is running, the app's switch is on, and the app is really playing sound (its status should say "Playing sound"). Only the default playback device is monitored.
 
**Browser tabs are grouped together.**
Apps are identified by process name, so every window of a browser shares one switch.
 
**Build error: Windows SDK / `Platform.xml` not found.**
Install the Windows 10 SDK (10.0.19041.0) from the Visual Studio Installer, then delete the `bin` and `obj` folders and rebuild.
 
**"File is locked" error when building.**
An old copy is still running in the tray. Right-click its tray icon and choose **Exit**.

 
## Known limitations
 
- Only the default playback device is monitored.
- An app counts as "playing" when its peak level is above a small threshold, so very quiet audio may be missed.
- Apps are matched by process name, not by individual window or tab.

## Contributing

Issues and pull requests are welcome. For larger changes, please open an issue first to discuss what you'd like to change.

## License

Released under the [MIT License](LICENSE).

## Disclaimer

This is an independent project and is not affiliated with, endorsed by, or sponsored by Spotify AB. "Spotify" is a trademark of Spotify AB.
