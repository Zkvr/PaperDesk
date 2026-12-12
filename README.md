<p align="center">
  <img src="media/hero.gif" width="100%" alt="PaperDesk · Sticky notes for Windows. Capture a screen region, turn the paper over to read a caption and find it again by its thumbnail. Works offline without an account.">
</p>

<p align="center">
  <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/PaperDesk-Setup-win-x64.exe"><img src="media/install.png" width="42%" alt="Install PaperDesk for Windows x64"></a>
  &nbsp;
  <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/PaperDesk-Portable-win-x64.zip"><img src="media/portable.png" width="42%" alt="Get the portable ZIP for Windows x64"></a>
</p>

<p align="center">
  <strong>Windows 10 &amp; 11 · x64</strong> &nbsp; / &nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/tag/v0.11.0-preview.1">0.11.0 preview 1</a> &nbsp; / &nbsp; <a href="https://github.com/Zkvr/PaperDesk/releases/download/v0.11.0-preview.1/SHA256SUMS.txt">SHA-256</a>
</p>

## Write on the back of a screenshot

Press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd> and draw a rectangle. When you let go, the image lands on your desktop. Flip it over to jot down a meeting time, a source or a question. You can still spot the image in the manager.

Want to choose where it lands? Pick **Capture a clip…** from the tray, then drag the cutout into place.

## A stack for each project

![Drag a card out of the manager, drop it on a stack, peel it away and crumple the top sheet into Trash.](media/stacks.gif)

Grab the dotted grip and drop one sheet on another. Pull a sheet free by its top edge. Send it to **Trash** and the one beneath comes into view.

Give a stack a name and choose **Attach file or link…** below the editor. Next time, open **Projects** to bring back the file and the last sheet you used together.

## Pick a look for each note

![The Ocean theme with notes in four colors and the paper appearance controls for texture, corners, shadow, transparency and size.](media/workspace.png)

Click the **color dot** to adjust the texture, corners and shadow of a single sheet. Choose **Graphite**, **Ocean** or **Clay** in Settings → Appearance to change the whole app.

Write checklists and tables, paste a picture and wrap text around it. In the manager, search by title or text, pin favorites and move several notes into a stack.

### Shortcuts

| Action | Keys |
| --- | --- |
| Write a new note | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>N</kbd> |
| Clip part of the screen | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd> |
| Bring notes forward | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd> |
| Find and open a note | <kbd>Ctrl</kbd> + <kbd>F</kbd>, then <kbd>Enter</kbd> |
| Open the manager’s shortcut guide | <kbd>F1</kbd> |

## Getting started

Run the installer or extract the entire portable ZIP to a writable folder and open `PaperDesk.exe`. Both packages include .NET and run on Windows 10 build 19041 or newer. The interface follows your Windows language in English or Russian.

This preview is unsigned. Before updating, export a JSON backup and exit PaperDesk from the tray.

<details>
<summary><strong>Where your notes live</strong></summary>

The installed app stores notes in `%LOCALAPPDATA%\PaperDesk\data`. The portable app uses the `data` folder next to `PaperDesk.exe`. Both work offline without an account.

A JSON backup includes notes, images and desktop stacks. To move settings too, close PaperDesk and copy the whole data folder. See the [backup and restore guide](docs/USER-GUIDE.md).

</details>

<details>
<summary><strong>Build PaperDesk on Windows</strong></summary>

Install the .NET SDK pinned in [global.json](global.json), then run

```powershell
dotnet build PaperDesk.sln -c Release
dotnet run --project PaperDesk.Desktop -c Release
```

The bundled editor runs Tiptap and ProseMirror inside Microsoft Edge WebView2. PaperDesk opens its built-in Windows editor if the runtime is missing. To rebuild the offline editor bundle, run `npm ci` and `npm run build` inside `PaperDesk.Desktop/WebEditor`.

[Packaging and release process](docs/RELEASING.md)

</details>

---

<p align="center">
  <a href="docs/USER-GUIDE.md">User guide</a> &nbsp; · &nbsp; <a href="CHANGELOG.md">Changelog</a> &nbsp; · &nbsp; Made by <a href="https://github.com/Zkvr">Zkvr</a>
</p>
