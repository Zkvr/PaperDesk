<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="media/cover.png">
    <img src="media/hero.gif" width="100%" alt="PaperDesk 1.0 for Windows. Sticky notes that feel like real paper. A yellow packing list curls back to reveal the next sheet in a stack.">
  </picture>
</p>

<p align="center">
  <a href="https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-Setup-win-x64.exe"><img width="46%" src="media/install.png" alt="Download PaperDesk for Windows x64"></a>
  &nbsp;
  <a href="https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-Portable-win-x64.zip"><img width="46%" src="media/portable.png" alt="Get the portable ZIP"></a>
</p>

<p align="center">
  <strong>PaperDesk 1.0.0</strong> &nbsp;·&nbsp; Windows 10 &amp; 11 x64 &nbsp;·&nbsp; English &amp; Russian &nbsp;·&nbsp; Works offline
  <br>
  <a href="https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-1.0.mp4">36-second tour with sound (MP4)</a> &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/tag/v1.0.0">Release notes</a> &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/SHA256SUMS.txt">SHA-256</a> &nbsp;·&nbsp; <a href="docs/USER-GUIDE.md">User guide</a>
</p>

You’ve found the perfect spot for sunrise. Now you need the picture, the train time and a reminder to pack the camera. **Put them right on your desktop.** PaperDesk keeps the pieces together, even after you close every tab.

## Write on the back of a screenshot

Press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd> and draw a rectangle. The view stays on your desk. Flip the clipping over, jot down *Meet here at 06:20*, then turn it face up again.

![A mountain photo becomes a desktop clipping. It moves, turns over for a caption and flips back to the photo.](media/capture.gif)

## Click straight through the paper

Pin your itinerary over the timetable. Press <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>T</kbd> to turn it into tracing paper. Pick the train through the sheet, then tap the little pencil to write again.

![A translucent note stays over the departures board while the 08:04 train is selected underneath it.](media/tracing.gif)

## Give the trip its own desk

Open a project to put everything else away. Spread out the tickets, the packing list and that photo. Check off the camera and the folder shows what’s left. Come back tomorrow and the sheets will be where you left them.

![PaperDesk opens the Dolomites project, spreads its sheets out and updates the task count as a box is checked.](media/projects.gif)

## A short stack for Sunday

A recipe on one sheet. Groceries on another. Drop one on top of the other, pull an arrow to peek at the next page, or peel the bottom handle to take one sheet with you.

![A shopping list lands on a pancake recipe. The page curls back, then a sheet peels away from the stack.](media/stacks.gif)

## Find the note you put away

Search across your notes, bring a sheet back to the desktop or give it a different paper and pen. The notebook follows Windows into the evening. Pick a theme yourself if you prefer.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="media/manager-ink.png">
  <img src="media/manager.png" width="100%" alt="PaperDesk’s notebook with search, note previews, a checklist and a photo from the Alps.">
</picture>

<p align="center">
  <a href="media/manager.png">Daylight</a> &nbsp;·&nbsp; <a href="media/manager-ink.png">Ink</a> &nbsp;·&nbsp; <a href="media/folders.png">Project folders</a> &nbsp;·&nbsp; <a href="media/folders-ink.png">Folders at night</a>
</p>

## Make your first note

1. [Run Setup](https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-Setup-win-x64.exe) for your Windows account. Prefer a folder you can move? [Extract the ZIP](https://github.com/Zkvr/PaperDesk/releases/download/v1.0.0/PaperDesk-Portable-win-x64.zip) to a writable location and open `PaperDesk.exe`.
2. Drag the welcome sheet onto a window, or press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>N</kbd> for a blank one.
3. Press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd> to bring the sheets back within reach.

**Before installing** &nbsp; Windows may show **Unknown publisher**. The 1.0 executables have no Authenticode certificate. [Check your download](docs/USER-GUIDE.md#verify-a-download) against the published hashes. In-app updates use a signed manifest.

<details>
<summary><strong>Moving from a preview or checking for updates?</strong></summary>

Export a JSON backup from **File**, then quit PaperDesk from the tray. Run Setup in the same folder. For a portable preview, keep the original and [move the data folder safely](docs/USER-GUIDE.md#update-paperdesk).

From 1.0 onward, **Settings → Updates** shows the installed version, release notes and available updates. PaperDesk can check GitHub daily. You decide when to download and install.

</details>

<details>
<summary><strong>Where do my notes live?</strong></summary>

Notes and images stay on your computer. No account is required. Installed copies use `%LOCALAPPDATA%\PaperDesk\data`. A fresh portable copy uses the `data` folder next to the app. **Settings** shows the active path. [Back up and restore your desk](docs/USER-GUIDE.md#back-up-and-restore).

</details>

<details>
<summary><strong>Build on Windows</strong></summary>

Install the [.NET SDK pinned here](global.json). From the repository root, run

```powershell
dotnet build PaperDesk.sln -c Release
dotnet run --project PaperDesk.Desktop -c Release
```

The packaged app includes .NET. The editor uses Tiptap and ProseMirror in WebView2, with a built-in Windows editor as a fallback. Rebuild the editor with `npm ci` and `npm run build` inside `PaperDesk.Desktop/WebEditor`. [Packaging and verification](docs/RELEASING.md) · [Third-party notices](licenses/)

</details>

---

<p align="center">
  <strong>PaperDesk</strong> &nbsp;·&nbsp; Made by <a href="https://github.com/Zkvr">Zkvr</a>
  <br>
  <a href="https://github.com/Zkvr/PaperDesk/releases/tag/v1.0.0">Download 1.0</a> &nbsp;·&nbsp; <a href="CHANGELOG.md">Changelog</a> &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/issues">Report a problem</a>
</p>
