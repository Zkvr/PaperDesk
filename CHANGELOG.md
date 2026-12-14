# PaperDesk changelog

## 1.0.0

- Drag a sheet over another app, pin it and turn it into adjustable tracing paper. Click through to the window underneath and come back with the pencil tab.
- Hide sheets in full screen with per-app exceptions. Pick English or Russian, follow Windows for light and dark mode, or choose your own theme.
- Open a project folder, see the next task, spread out up to six sheets and return to your previous desk. Projects keep their layout.
- Pull an arrow to peek into a stack. Pages bend around the grip as you move them. Fixed a gap and a dark seam at the corner of turning pages.
- Delete a selected image like text and undo the change in either editor. Keep edits and attachments together when saving.
- Check stable GitHub releases from Settings, read the installed version’s changes offline and download verified updates. The app backs up local data before switching versions.

[Installation and migration](docs/USER-GUIDE.md) · [Release 1.0.0](https://github.com/Zkvr/PaperDesk/releases/tag/v1.0.0)

## 0.11.0-preview.1

- Press **Ctrl+Alt+S** and drag over part of your screen to keep it on your desktop. Turn the clip over to write a caption.
- Spot images in the manager before opening a note. Try the new paper finishes and smoother stack landings.
- Keep separate drafts when edits collide during a storage failure. PaperDesk now waits for the web editor to confirm changes before tray exit or installer handoff.
- Open very long plain notes that previously exceeded the Markdown parser's stack limit. Damaged PNG attachments are rejected during backup restore.

## 0.10.0-beta

- Attach a file or link to a named stack and reopen it from Projects.
- Learn project shortcuts and paper gestures from the themed Help panel.
- Hide desktop notes from the compact tray menu and restore their previous layout.
- Find appearance, behavior, and shortcuts in separate Settings sections.

## 0.9.2-beta

- Keep the incoming sheet visible from release to contact while stacking.

## 0.9.1-beta

- Put incoming notes at the top of the stack and keep that order when peeling, turning pages, or restoring backups.

## 0.9.0-beta

- Keep the grabbed point under the pointer when dragging a manager card to the desktop.
- Show the full stack badge in the manager grid.
- Carry the incoming sheet from the release point onto the stack and unroll its free edge over the sheet beneath it.

## 0.8.0-beta

- Restore open desktop notes and stacks after exiting PaperDesk from the tray and launching it again.
- Reuse the Windows desktop layer across open sheets and limit retries when Explorer cannot provide it.
- Add an optional lightweight editor that uses the built-in Windows controls after restarting PaperDesk.
- Show compatible GitHub updates beside Settings. Installed copies open Setup and portable copies replace their program files and restart with the same data folder.

## 0.7.0-rc

- The Windows app, installer, GitHub tag check and WinGet manifests use the same version.
- Release builds produce an offline x64 installer, a portable ZIP and SHA-256 checksums. The release candidate is marked as a prerelease.
- Added a Windows guide for installation, updates, backup, recovery, and local storage.

## 0.6.0-beta

- Graphite, Ocean and Clay themes apply immediately.
- Notes have 12 paper colors, three textures, corner and shadow options, paper transparency, and six desktop sizes.
- Optional edge snapping works with animations turned off. Paper motion follows the Windows animation preference.

## 0.5.0-beta

- Keyboard search, favorites at the top of each group, and bulk extraction from stacks.
- Duplicate notes with attachments and styling. The manager and desktop sheets share the saved text size.
- Optional sample note and a shortcut and gesture guide under F1.

## 0.4.0-beta

- Virtualized card layouts, faster incremental list updates, and recovery for notes placed on a disconnected display.
- Improved WebView2 lifetime management, Windows packaging checks and build audits.
