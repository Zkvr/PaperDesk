# What ships with PaperDesk

The following notices cover third-party components. Each keeps its own terms. They do not grant rights to the PaperDesk source code, name or artwork.

## Windows packages

The [runtime inventory](components.json) maps the external entries in the self-contained application's `PaperDesk.deps.json` to their notices.

| Component | Origin and terms |
| --- | --- |
| .NET runtime and Windows Desktop 10.0.14 | [MIT](Microsoft.DotNet-LICENSE.txt) and the [runtime notices](Microsoft.DotNet-NOTICES.txt) |
| Microsoft.Windows.SDK.NET.dll and WinRT.Runtime.dll | [C#/WinRT](https://github.com/microsoft/CsWinRT) projection and runtime, [MIT](Microsoft.CsWinRT-LICENSE.txt). The [Windows SDK](https://aka.ms/WinSDKLicenseURL) supplies the targeting pack. |
| Microsoft.Data.Sqlite.Core 10.0.0 | [MIT](Microsoft.Data.Sqlite-LICENSE.txt) |
| SQLitePCLRaw.core and SQLitePCLRaw.provider.winsqlite3 2.1.11 | [Apache 2.0](SQLitePCLRaw-LICENSE.txt) and [notices](SQLitePCLRaw-NOTICE.txt). PaperDesk calls Windows' own SQLite library. |
| Microsoft.Web.WebView2 1.0.4314.35 | [SDK terms](Microsoft.Web.WebView2-LICENSE.txt) and [notices](Microsoft.Web.WebView2-NOTICE.txt) for the loader and managed assemblies. The browser runtime is separate. |
| VirtualizingWrapPanel 2.5.4 | [MIT](VirtualizingWrapPanel-LICENSE.txt) |
| Tiptap 3.33.0, ProseMirror and other editor libraries | The editor includes the MIT notices and versions in [THIRD-PARTY-NOTICES.txt](../PaperDesk.Desktop/WebEditor/THIRD-PARTY-NOTICES.txt). In an installed or extracted package look in `WebEditor` beside the program. |
| Inno Setup 7.1.1 | Setup uses [Inno Setup](https://jrsoftware.org/isinfo.php) by Jordan Russell and Martijn Laan under [these terms](InnoSetup-LICENSE.txt). |

## Lettering and illustration

The app embeds static font weights generated with fontTools from the Google Fonts distributions of [Onest](Onest-OFL.txt) and [Caveat](Caveat-OFL.txt). Both use the SIL Open Font License 1.1. The source of the PaperDesk mark is [mark.svg](../PaperDesk.Desktop/Assets/mark.svg). The mountains, paper grain and folder shapes in the app are drawn with WPF.

## Maintaining the inventory

Run the editor build from its lockfile. It checks license files for every production dependency and regenerates the notice bundle. Packaging checks the published runtime inventory and the editor notice list. Review the upstream terms and replace the relevant notices whenever a dependency changes.
