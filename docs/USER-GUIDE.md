# PaperDesk for Windows

[Install 1.0](https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-Setup-win-x64.exe) · [Portable ZIP](https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-Portable-win-x64.zip) · [See the tour](https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-1.0.mp4) · [All releases](https://github.com/Zkvr/PaperDesk/releases)

Use Windows 10 build 19041 or newer on x64, including Windows 11. The packages include .NET. If Microsoft Edge WebView2 is unavailable, PaperDesk opens its built-in Windows editor. Both editors work offline.

## Install or unpack

- **Setup** installs for your Windows account. Run `PaperDesk-Setup-win-x64.exe`. To remove the app, use Windows **Settings → Apps → Installed apps**. Your library stays in your profile.
- **Portable** keeps a fresh library in a `data` folder next to the program. Extract the entire ZIP into a writable folder and run `PaperDesk.exe`. Keep that folder when moving between machines.

### Verify a download

The 1.0 executables do not carry a Windows Authenticode signature. Windows may identify an unknown publisher. Only download from the [official release](https://github.com/Zkvr/PaperDesk/releases/tag/v1.0.0). Compare the full result with the matching line in [SHA256SUMS.txt](https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/SHA256SUMS.txt). If you see a mismatch, discard the file.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\PaperDesk-Setup-win-x64.exe
```

For the portable build substitute `PaperDesk-Portable-win-x64.zip`. The [release verification script](RELEASING.md#verify-the-package-signature) can also check either package against the signed update manifest with a trusted copy of the PaperDesk public key.

## Your first five minutes

| To do this | Try this |
| --- | --- |
| Make a sheet | Drag the welcome sheet onto the desktop or a window, or use **Ctrl+Alt+N**. |
| Bring sheets forward | Press **Ctrl+Alt+Space**. Use **Hide notes** and **Restore desktop notes** in the tray for a clear desktop. |
| Save part of the screen | Press **Ctrl+Alt+S** and drag a box. **Esc** cancels. For manual placement choose **Capture a clip…** from the tray, select an area, then drag or press **Enter**. |
| Annotate a clip | Choose **Flip to add a caption**. Write on the back, then choose **Show the clipped image**. |
| Remove a picture from text | Select the image and press **Delete** or **Backspace**. Use **Ctrl+Z** to undo while editing. |
| Make a stack | Drag one sheet by the top grip onto another. Pull the bottom handle to peel off one sheet. |
| Turn a page | Drag the right arrow left to peek. Slide back to cancel. Click an arrow, scroll over the controls or press **Ctrl+PageUp** / **Ctrl+PageDown**. |
| Find a note | Use **Ctrl+F** in the manager. **F1** shows shortcuts and gestures. |
| Close the app completely | Choose **File → Quit PaperDesk** or **Quit** in the tray. |

Click the paper-colored dot to choose a finish. In **Settings**, choose the language or follow Windows. **Appearance** lets you keep the system theme or choose your own. The lightweight editor option in **Behavior** takes effect after a restart.

## Work over another window

Use the pin to keep a sheet in front. **Settings → Over other apps** controls automatic pinning on drop, full-screen hiding and exceptions by executable name. A normally maximized window stays usable with your sheets. For a game or presentation that behaves differently, add its executable to the appropriate list and save.

The sheet mode control offers **Edit**, **Read** and **Tracing paper**. Use **Ctrl+Shift+T** on the active sheet to click through it. Adjust the paper density, then use the pencil tab, **Return to editing** in the tray or **Ctrl+Alt+Space** to type again.

## Make room for a project

In **Projects**, create a folder or start with an existing stack. Add notes and optionally attach a file or website. A linked file stays in its original location, so keep a separate copy of the file when moving your library.

**Open project** clears the other sheets from view. New sheets and clips go into this project. **Spread out** places up to six sheets side by side. **Gather** brings them back into the stack. Click **×** beside the project name or choose **Return to my desk** in the tray to restore the previous desk. The project keeps its layout.

![The project shelf in PaperDesk](../media/folders.png)

## Update PaperDesk

**Coming from a preview?** First [make a backup](#back-up-and-restore), then quit from the tray. Run Setup in the same folder. For a portable preview, extract the 1.0 ZIP into a new folder. With both apps closed, copy the old `data` folder beside the new `PaperDesk.exe`. Verify the new library before moving the original. If you already specify `--data`, use the same path.

**From version 1.0**, open **Settings → Updates → Check for updates**. You can also leave automatic checks enabled. PaperDesk checks GitHub Releases daily while running and lets you know about new stable versions. Turn this off in the same pane and save your settings to avoid automatic checks. The current version’s notes are available offline.

1. Read the changes and select **Download update**. You can cancel during the transfer. PaperDesk checks the signed manifest, package size and SHA-256.
2. Save pending settings. Choose **Install and close** for Setup or **Open new version** for portable. PaperDesk waits for edits to save and makes a local recovery copy before handing over. If a save, verification or backup fails, resolve the warning and try again.
3. For a portable update, the new application opens from a sibling folder. **Keep the previous folder** if it holds your data. The new copy can refer to it through `PaperDesk.profile.txt`. Check the active data path in Settings before moving anything. **Save ZIP…** is available for a manual update.

## Back up and restore

- **File → Export a backup… → JSON backup** includes notes, images, archive, trash, stacks, projects and paper choices. Markdown is a reading copy of the text.
- **File → Restore backup…** opens a JSON snapshot in a separate profile. PaperDesk keeps up to seven automatic snapshots per changed profile, at most one per hour. Earlier snapshots may include permanently deleted content.
- **File → Import notes…** adds notes to the current profile. A matching ID becomes a separate copy.
- To include app settings, quit PaperDesk and copy the entire active data folder. Installed copies normally use `%LOCALAPPDATA%\PaperDesk\data`. Check **Settings** for the actual location. Restore with PaperDesk closed and keep the original until the restored library opens correctly.

No account is required. Notes, images and settings are stored locally. Update checks contact GitHub for release information without sending note contents. Backups and recovery copies can include private text and images. Protect them as you would the original library.
