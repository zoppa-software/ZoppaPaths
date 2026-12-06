# zpaths

zpaths lets you save frequently used files, folders, and URLs and open them from a Windows terminal. Run `zpaths` with no arguments to open the picker, or run `zpaths list` to list your saved entries.

[日本語](README.ja.md)

## Repository layout

| Directory | Contents |
| --- | --- |
| [`src/`](src/) | Application source |
| [`tests/`](tests/) | xUnit tests |
| [`installer/`](installer/) | Installer project and build scripts |
| [`docs/`](docs/) | [Design document](docs/design_doc.md) (Japanese) |

The solution files are at the repository root.

## Usage

![The zpaths picker showing sample entries and the description editor](docs/picker-snapshot.png)

Editing the selected entry with Ctrl+D.

### Register entries and edit descriptions

- To add an entry with a description, run `zpaths add --summary "Project notes" "<target>"`.
- To set or update the description of an existing entry, run `zpaths summary "Project notes" "<registered target>"`. Pass an empty description to clear it.

In the picker, select an entry and press Ctrl+D or run `:summary` to edit its description. The upper status row shows instructions, and the command row shows the existing description after `:summary`. Press Enter to save or Esc to cancel. Save an empty description to clear it. You can also update it directly with `:summary "New description"`.

New entries appear first when the picker is sorted by recent use. Editing a description leaves the recent-use order intact.

### Picker controls and status

The upper status row shows results and errors. The lower row shows the sort order, filter, current selection, and total entry count. Press Esc to turn the lower row into a command prompt.

Press E to show the selected entry in File Explorer. You can also press Esc, type `explorer`, and press Enter. For a folder, File Explorer opens it. For a file, File Explorer opens the parent folder and selects the file. The picker stays open. To open a web URL or another URI, select it and press Enter.

## Where entries are stored

zpaths stores entries in `%LOCALAPPDATA%\zoppa_software\ZoppaPaths\paths.txt`. When this file exists, zpaths uses it. Otherwise, at startup it looks for an earlier copy first in `%LOCALAPPDATA%\ZoppaPaths\paths.txt` and then beside the executable. It copies the first file it finds to the current location.
