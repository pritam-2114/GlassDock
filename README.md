# GlassDock

A Windows dock that follows the pointer, a menu bar that works with running apps, and a compact media player. Built with **C# · WPF · Win32**.

This is my desktop branch of [OpenDock](https://github.com/leemadov/OpenDock/tree/09d9ce630eceb8ebc0ed3121892f5550b12bddee). I worked on how the shell responds when you move quickly between windows, drag files, and open or dismiss menus.

## What changed

| Interaction | Implementation |
| --- | --- |
| Move along the dock | [DockMotion](src/DockMotion.cs) projects both edges of each icon onto a curve. Adjacent icons spread apart as they grow. |
| Open a folder from another app | [Finder](src/FinderWorkspace.cs) brings the matching tab forward, even during a minimize. The window zooms in while the drive list loads in the background. |
| Switch between apps | [WindowEffects](src/WindowEffects.cs) handles interrupted transitions. [Preview](src/Preview.cs) shows live windows and close actions. |
| Use the system tray | [BackgroundApps](src/BackgroundApps.cs) and [TrayPopup](src/TrayPopup.cs) share menu positioning and dismissal logic across tray apps. |
| Move files | [FileDrag](src/FileDrag.cs) starts a Windows file drag from the Downloads stack. [TrashSelection](src/TrashSelection.cs) handles selected items in Trash. |
| Expand the player | [Island](src/Island.cs) and [GlassRim](src/GlassRim.cs) keep the artwork, controls and reflection inside the changing curve. |

The Dock keeps its animation timing under load. It refreshes reflections less often and uses smaller thumbnails when memory or CPU is tight. Clicking an app again during a Genie animation reverses it. During ChatGPT and Codex sign-in, automatic window changes skip the effect to avoid replaying an old frame.

### Opening folders from other apps

With Finder enabled, the Dock, Win+E and **Open in Finder** go to Finder directly. Windows handles its normal folder command first. This lets apps that call `SHOpenFolderAndSelectItems` finish selecting a file. GlassDock then opens that folder in Finder and dismisses the new Explorer view once Finder is active. Explorer can appear briefly during the handoff.

The switch removes GlassDock’s old default folder and drive overrides. Existing Explorer windows, special folders and multiple selections stay in Explorer. Use **Open in Explorer** inside Finder to request a native window.

## Build and try it

Use a Windows 10 or 11 desktop with .NET Framework 4.8. In the repository root, open PowerShell and run

```powershell
.\build.bat
.\bin\GlassDock.exe
```

The app can hide the Windows taskbar. **Ctrl + Alt + F12** returns to Windows. You can also run `.\bin\GlassDock.exe --quit` from the same folder. **Alt + Space** opens search.

Use the **desktop** branch for these changes. The in-app updater points to the original project. Update notices default to off for new installations of this fork. To update this build, pull the branch and rebuild. Some elevated windows restrict preview and tray actions.

## A bug worth testing

During expansion the player could stretch a reflection sampled from a 20-pixel-high pill across a 128-pixel-high panel. For a few frames, the corners looked square. The renderer now draws a rounded outline until a matching reflection arrives. The [regression test](CheckIsland.cs) checks pixels outside the curve during opening, closing and a quick reversal.

Run these checks after building, in an interactive desktop session. Temporary test windows may appear.

```powershell
.\Run-DesktopTests.ps1
.\BuildToggle.ps1
.\bin\CheckToggle.exe
.\BuildHover.ps1
.\bin\CheckHover.exe 100 0 pressure
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:bin\DockMotionTests.exe src\DockMotion.cs DockMotionTests.cs
.\bin\DockMotionTests.exe
.\BuildIsland.ps1
.\bin\CheckIsland.exe
```

The optional [idle screen](Idle/TahoeIdle.cs) builds separately. The main build does not install it.

[Original documentation](UPSTREAM.md) · [MIT license](LICENSE) · [Third-party notices](licenses) · [More projects](https://github.com/pritam-2114)
