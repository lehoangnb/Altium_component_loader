# PartLoader

**English** · [Tiếng Việt](README.vi.md)

Gets symbols, footprints and 3D models from **SamacSys (Component Search Engine)**, **EasyEDA (LCSC)** and **SnapEDA**, and places them straight into an Altium Designer schematic.

- Search three sources in one window. SamacSys and EasyEDA: preview, then place with one button. SnapEDA: download inside the app, and PartLoader places the part.
- Keeps all parts in one pair of `SchLib` + `PcbLib` files and adds them to **Installed Libraries** by itself.
- Takes downloaded files (`.zip`, `.IntLib`, `.SchLib`, `.PcbLib`, `.epw`) and imports the libraries of older loaders.
- Opens from the **PartLoader** button inside Altium.
- In English (default) and Vietnamese.

**Contents**: [Get the installer](#get-the-installer) · [Installation](#installation) · [Usage](#usage) · [Settings and account](#settings-and-account) · [For maintainers](#for-maintainers)

## Get the installer

Download `PartLoader-Setup-<version>.exe` from the [Releases](https://github.com/lehoangnb/Altium_component_loader/releases/latest) page. The `.zip` on the same page is for those who do not want an installer.

The installer is not digitally signed yet, so Windows SmartScreen may show a warning. Only run a file downloaded from the page above.

**To build the installer yourself** from the source, you need Windows, Git and .NET SDK 9.0.200 or later. In PowerShell:

```powershell
git clone https://github.com/lehoangnb/Altium_component_loader.git
cd Altium_component_loader
.\build.ps1
```

The installer `PartLoader-Setup-<version>.exe` and the `.zip` are then in the `dist` folder.

## Installation

1. Save your work, close Altium, then run `PartLoader-Setup-<version>.exe`. Administrator rights are not needed.
2. Choose the language, where to install the program, and the **folder for the part library**. Both paths must have no accented letters, for example `D:\PartLoader`.
3. Open PartLoader, go to **Settings…** and enter your SamacSys account (if you use that source). From the next start of Altium, the **PartLoader** button is next to the Help menu and in the Tools menu.

If the folder already has a library, the installer leaves it as it is and PartLoader goes on using it. If not, the installer creates an empty one, so that Altium lists it from its next start. When you choose another folder, the old library stays where it was and is not moved. To update, run the new installer; your previous choices are filled in. Versions up to 1.5.1 were only in Vietnamese, so after updating from one of them PartLoader is in English until you choose Vietnamese.

To uninstall, use the list of apps in Windows Settings. The library and the settings are kept.

**Without the installer**: unpack `PartLoader-<version>.zip`, run `PartLoader.exe`, close Altium, then press **Add button** in Settings. If you move the folder, press **Add button** again. To uninstall, press **Remove button**, then delete the folder.

Requires 64-bit Windows 10 or later (.NET Framework 4.8 is included). The SnapEDA page in the app uses WebView2, which Windows 11 and most Windows 10 computers have. Without it, PartLoader opens your usual browser and picks up the files from the Downloads folder.

## Usage

| Task | How |
|---|---|
| Get a part from SamacSys | Type the part number, press Enter, select the part, press **Place in schematic** |
| Get a part from EasyEDA | Type the manufacturer's part number or the LCSC number (`C7593`), choose **EasyEDA** next to the search box, press Enter, select the part, press **Place in schematic**. No account needed |
| Get a part from SnapEDA | Type the part number, choose **SnapEDA**, press Enter, choose the part and download the **Altium** format right in the **Search results** tab. PartLoader puts it in the library and places it in the schematic (clear the box at the top of the page to only save it) |
| Use a downloaded file | **Open downloaded file…**, or drag a `.zip`, `.IntLib`, `.SchLib`, `.PcbLib` or `.epw` file into the window |
| Place a part again | **My library** tab, double-click the part |
| Delete parts | **My library** tab, select one or more rows (Ctrl, Shift, Ctrl+A), press **Delete…** or the Delete key |
| Import from an older loader | **My library** tab, press **Import old library…**, tick the parts you want, press **Import** |

Every start begins with SamacSys as the source. When SamacSys does not have the part, or has no symbol for it yet, PartLoader looks for that exact part number on EasyEDA; if EasyEDA does not have it either, it opens the SnapEDA page.

While placing, the part follows the mouse: click to drop it, Space to rotate, Esc to finish.

SnapEDA needs you to sign in only once; PartLoader does not read that password. SnapEDA's terms (section 5.1 j) forbid software to search and download by itself without their permission, so choosing the part and pressing download is up to you.

### Parts from EasyEDA

- **Copyright**: symbols, footprints and 3D models come from the **JLCEDA/EasyEDA Official Library** (<https://lceda.cn/>, <https://easyeda.com>), copyright JLCEDA/EasyEDA. The notice that comes with the data only clears use in commercial designs *when used in JLCEDA/EasyEDA*. Ask them before using it for a commercial product designed in Altium. The source and the full notice are in the symbol's `Library Source` and `Library License` parameters; do not delete them.
- **Limits**: the server refuses requests for a few minutes after about ten in a row. PartLoader only downloads the selected part and does not retry by itself. EasyEDA's terms forbid automated bulk downloads.
- **Check the result**: PartLoader redraws the part from EasyEDA's data and says in the status bar when something had to be replaced, such as pads with unusual shapes or parts with several units. Solder paste follows Altium's rules, plus any paste areas drawn separately in EasyEDA.

### The shared library

All parts are in one pair of files in the library folder (`Documents\PartLoader` by default):

- `PartLoader.SchLib` and `PartLoader.PcbLib`: the library to use in Altium. PartLoader adds both to **Installed Libraries**.
- `PartLoader.json`: manufacturer, description and source of each part. The library still works without this file.
- `.bak`: the copy from just before the last addition or deletion.

The library is added to **Installed Libraries** during installation and whenever PartLoader opens, whether Altium is open or closed. PartLoader creates any missing library file as an empty one, so the library shows in Altium even before it has parts. If you remove the library from that list, PartLoader adds it again; to manage the list yourself, clear **Add the part library to Altium's Installed Libraries automatically** in Settings. After you change the library folder or uninstall PartLoader, the old library stays in the list, because old drawings may still use it.

PartLoader touches no parts other than those being added or deleted, so you can edit the library in Altium. When you download a part number that you already have but the content differs, PartLoader asks whether to use the existing one or add the new one as `<part number>_2`. Parts with identical footprints share one footprint.

If you are editing the library in Altium, **save it before adding or deleting parts**. Altium reloads the library when the file changes; if you then save your unfinished copy over it, newly added parts are lost and deleted parts come back.

**Delete…** removes the symbol, along with the footprint and 3D model if no other part uses them. Parts already placed in schematics and PCBs stay, but can no longer be updated from the library. When the last part is deleted, an empty library remains, so that Altium does not report a missing file.

### Importing from older loaders

PartLoader finds the libraries of the **SamacSys Altium Library Loader** (`SamacSys.SchLib`) and the **SnapEDA Altium Plugin** through their buttons in Altium's menus and their default installation folders. For a library somewhere else, press **Choose folder…**; subfolders are read too, except `History`, `Temp`, `Backup…`.

- Old libraries are only read, never changed.
- Parts whose name is already in the library are gray and not ticked. If you tick one anyway, it is added as `<part number>_2`. When several old files have the same part number, the one in the newest file is ticked.
- A symbol whose footprint is in another library keeps its link to that library.
- Old drawings still point to the old library, so do not delete it while you use those drawings.

Version 1.0 kept each part in its own folder. On its first run, version 1.1 or later copies those parts into the shared library and leaves the old folders in place, because old schematics may still point to them.

## Settings and account

- Settings are in `%APPDATA%\PartLoader\settings.json`. The SamacSys password is encrypted for your Windows account, so after copying the file to another computer or account you have to enter the password again.
- Language: change it under **Language / Ngôn ngữ** in Settings; the window reopens in the new language right away. Messages shown inside Altium follow it too.
- Proxy: PartLoader uses the Windows settings. To use another proxy, enter it as `host:port` in Settings.
- SamacSys symbols are drawn in Altium style (yellow box); this can be turned off in Settings.

## For maintainers

```powershell
.\build.ps1
```

This runs the tests, then makes `dist\PartLoader`, the zip file and the installer `dist\PartLoader-Setup-<version>.exe`. It needs .NET SDK 9.0.200 or later. The version is set in one place only: `Directory.Build.props`.

```
src/PartLoader.Core      all the processing, without a user interface
  Texts.cs               language of the user interface and messages
  Design.cs              the model in between: Symbol, Footprint
  Altium/                reads and writes SchLib, PcbLib, IntLib (without Altium)
  Sources/               SamacSys, EasyEDA, SnapEDA, downloaded files, libraries of older loaders
  PartStore.cs           the shared library on disk
  Installation.cs        installs and uninstalls the program
  Bridge/                the button in Altium's menus and the command to place a part
src/PartLoader.App       the WinForms user interface
src/PartLoader.Setup     the installer: one exe file with the program inside
altium/                  the script that runs in Altium: opens the app, places parts
tests/PartLoader.Tests   the tests, which need neither a network nor Altium
```

Data flow: source → `PartFiles` (SchLib + PcbLib) → `PartStore` → `AltiumBridge`.

- **Text shown to the user**: write both languages where the text is used, `T("English", "Tiếng Việt")`. Do not keep such texts in `const` or `static readonly` fields, because the language can change while the program runs. The Altium script gets its texts through the `@@…@@` marks.
- **Documentation**: `README.md` and `README.vi.md` have the same content; change both.
- **Adding a source**: write a class in `Sources/` that returns `PartFiles`, then call `store.Save` from `MainForm`. A source with only drawing data builds a `Symbol` and a `Footprint`, then uses `SchLib.Write` and `PcbLib.Write`.
- **New SamacSys drawing command**: the status bar says "Skipped an unsupported drawing command". Add a `case` in `SamacSysDrawing.Run`.
- **New EasyEDA shape**: the status bar says "Skipped an unsupported shape". Add a `case` in `EasyEdaDrawing`. The unit is 10 mil and the Y axis points down. The 3D position is worked out from the outline drawn on the footprint and the OBJ mesh, because EasyEDA does not give the model's origin. The format has no official documentation; how to call the server was learned from [EasyEDALoader](https://github.com/expired6978/EasyEDALoader) (GPL-3.0), without reusing its code.
- **Merging libraries** (`SchLib.Merge`, `PcbLib.Merge`): copies each part's storage as it is, and changes only the lists at the start of the file, the names and the links. Do not read parts and draw them again, because that loses what the user has added in Altium.
- **Removing from a library** (`SchLib.Remove`, `PcbLib.Remove`): 3D models are referred to by number, so the remaining ones have to be renumbered.
- **SnapEDA page** (`SnapEdaView.cs`): only a browser and a place to receive files. Do not add code that clicks or reads the page; full automation needs the official API from <https://www.snapeda.com/get-api/>.
- **Altium reports an error when reading a footprint**: Altium rejects the whole footprint if a single byte is out of place. The default blocks in `PcbLib.cs` come from a file saved by Altium 26; compare with a new file when needed.
- **Altium draws a gray box instead of the 3D model**: the component body cannot find its model. `MODEL.CHECKSUM` in the body is unsigned, while `CHECKSUM` in the list of models is signed. The body's outline and height come from the STEP file itself (`StepSize.cs`). When the app opens, `PartStore.Repair` fixes bodies written by version 1.3.0 and earlier; bodies that Altium has saved since are left alone.
- **Script `altium/PartLoader.pas`**: keep it small. An uncaught error stops Altium in its debugger. The `@@…@@` marks are replaced when PartLoader writes the script.
- **Menu**: Altium overwrites `DXP.RCS` when it closes, so it can only be changed while Altium is closed. The previous copy is kept as `DXP.RCS.PartLoader.bak`.
- **The installer** must not change, move or delete any file that is already in the library folder, and only creates missing library files; `InstallationTests` checks this. Uninstalling deletes only the installed files, by name, because the library may be in the same folder as the program. To try the installer without touching the real computer: `PartLoader-Setup-<version>.exe --data <temporary folder>`, then choose an installation folder inside the temporary folder.
- **Installed Libraries** (`AltiumLibraries.cs`): the list is in the registry; Altium reads it on start and overwrites it on closing, so it can only be changed while Altium is closed. While Altium is open, the script's `AddLibraries` procedure adds the files listed in `altium\libraries.txt`, then copies that list to `added.txt`. Sending Altium a command brings its window to the front, so PartLoader only does so when `added.txt` does not match.
- To try the app without touching the real settings: `PartLoader.exe --data <temporary folder>`. The library folder is still the usual one until you change it in Settings.
- Placing a part calls `X2.EXE -RScriptingSystem:RunScript(...)`: an open Altium takes the command and no second copy starts.
