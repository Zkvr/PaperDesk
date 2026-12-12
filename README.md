<p align="center">
  <img src="media/paperdesk-river.png" alt="PaperDesk — Notes and clippings for Windows. A river photo on yellow paper overlaps a mint green note." width="100%">
</p>

<p align="center">
  <a href="#start-writing"><strong>Download for Windows</strong></a>
  &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/PaperDesk-0.11.mp4">Full tour · MP4 · 27s</a>
  &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/tag/v0.11.0-preview.1">Release notes</a>
</p>

Keep notes, checklists, and screen clips on your Windows desktop. Group them into project stacks or leave a single reminder in view. PaperDesk works offline without an account.

## New in 0.11 · Screen clips

Press **Ctrl+Alt+S**, draw a rectangle, and release. The part of the screen you selected lands on your desktop as a sheet of paper. Flip it over to add a caption. The image stays visible on its card in the manager.

<p align="center">
  <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/PaperDesk-0.11.mp4"><img src="media/river-walk.gif" width="520" alt="A river view becomes a desktop clip. It turns over to reveal a meeting reminder, then appears in the manager."></a>
</p>

<p align="center">
  <strong>Short videos</strong> &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/01-Screen-Clips.mp4">Capture</a> &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/02-Captions.mp4">Flip and caption</a> &nbsp;·&nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/03-Image-Previews.mp4">Image previews</a>
</p>

## From the manager to the desktop

Pick up a note card in the manager, drag it onto an open spot on the Windows desktop, and let go.

<img src="media/move-to-desktop.gif" width="544" alt="The cursor drags a checklist from the manager onto the desktop.">

## Desktop notes and stacks

### Put a sheet on top

Use the upper grip to move a note. Drop it over another note or stack. The incoming sheet becomes **1 of 3** here, with the previous top sheet directly below.

<img src="media/place-on-stack.gif" width="544" alt="The yellow checklist lands above two sheets in Fieldwork.">

### Peel and move a sheet

A short sideways tug bends the corner while the top holds. Pull back toward the top edge to free the sheet, then carry it straight to the other stack.

<img src="media/peel-and-transfer.gif" width="544" alt="The cursor tries a sideways tug, peels the yellow note free, and lays it on top of the Weekend stack.">

### Discard the top sheet

Click the trash icon. The upper note crumples, revealing the note just beneath it.

<img src="media/discard-top-sheet.gif" width="544" alt="The yellow checklist crumples, revealing Weekend ideas.">

## Themes and paper

Switch between Graphite, Ocean, and Clay in **Settings → Appearance**. The theme applies immediately to the manager, settings, help, and tray menu.

![PaperDesk manager in the Ocean theme with pastel paper cards and a checklist.](media/manager-ocean.png)

Click the color dot on a sheet to choose its color, texture, corners, shadow, transparency, and size.

<p align="center">
  <img src="media/paper-appearance.png" width="520" alt="A compact desktop note with the paper appearance panel open.">
</p>

## Write and organize

- Edit checklists, tables, and spoilers on the paper. Paste or drag in an image and choose inline, wrap, or overlay placement.
- Find a note with **Ctrl+F** and open it with **Enter**. Keep favorites at the top and move several notes into a stack together.
- Export notes, images, and desktop stacks to a JSON backup you can restore on another PC.

## Project files

Select a note from a named stack and choose **Attach file or link…** below the editor. The **Projects** menu can reopen that file or link and return to the last sheet in its stack. The **Help → Projects** tab has examples to try.

## Start writing

PaperDesk runs on Windows 10 build 19041 or newer and Windows 11 (x64). Both packages include .NET. The app follows the Windows display language for English and Russian.

| Download | Open |
| --- | --- |
| [Installer](https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/PaperDesk-Setup-win-x64.exe) | Run setup to add PaperDesk to Windows. |
| [Portable ZIP](https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/PaperDesk-Portable-win-x64.zip) | Extract to a writable folder and open `PaperDesk.exe`. |

Use **Ctrl+Alt+N** for a new desktop note and **Ctrl+Alt+Space** to bring your notes forward. Press **F1** in the manager for shortcuts and stack gestures.

[Installation and backups](docs/USER-GUIDE.md) · [SHA-256 checksums](https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/SHA256SUMS.txt) · [Changelog](CHANGELOG.md)

## Build from source

On Windows, install the .NET SDK specified in `global.json` and run `dotnet build PaperDesk.sln -c Release`. To run the built app, use `dotnet run --project PaperDesk.Desktop -c Release`.

The Windows editor uses Tiptap and ProseMirror inside Microsoft Edge WebView2. The editor bundle ships with the application and works offline. On PCs without the WebView2 Runtime, PaperDesk opens the built-in Windows editor. To rebuild the editor bundle after changing it, run `npm ci` and `npm run build` in `PaperDesk.Desktop/WebEditor`.

[Packaging and release process](docs/RELEASING.md)

Made by [Zkvr](https://github.com/Zkvr).
