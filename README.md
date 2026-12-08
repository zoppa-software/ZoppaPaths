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

Run `zpaths filter project notes` to open the picker with entries that contain both terms. Use `zpaths filter --any project notes` to match either term, or `zpaths filter "project notes"` to search for the whole phrase. Each term can match either the path or the description, ignoring case. Use the same syntax with `filterlist` to print matches in saved order.

In an open picker, press Ctrl+F to open the `:filter` prompt. Use `:filter project notes` to match both terms, `:filter --any project notes` to match either term, or `:filter "project notes"` to match the whole phrase. Run `:filter` with no arguments to clear it. Ctrl+S switches between recent-use and name order, and Ctrl+Q closes the picker.

The upper status row shows results and errors. The lower row shows the sort order, filter, current selection, and total entry count. Press Esc to turn the lower row into a command prompt.

Press E to show the selected entry in File Explorer. You can also press Esc, type `explorer`, and press Enter. For a folder, File Explorer opens it. For a file, File Explorer opens the parent folder and selects the file. The picker stays open. To open a web URL or another URI, select it and press Enter.

### Save paths from AI-generated answers

In an AI coding assistant that can run local commands, try this prompt:

> If your answer mentions a file or folder path, ask me before saving it. Once I confirm, run `zpaths add --summary "From this conversation" "<path>"` for each approved path. Then run `zpaths list` and verify that the entries appear.

**Codex on Windows:** If Codex runs as an offline Windows user such as `CodexSandboxOffline`, grant that account **Modify** permission on the `paths.txt` file described below. In File Explorer, open the file's **Properties → Security → Edit**, select or add the account, and allow **Modify**. Use the account returned by `whoami` in the Codex session if the name differs. If the file does not exist yet, create it by registering an entry in your regular terminal first. The Codex session's filesystem policy must also allow writes to the file.

## Where entries are stored

zpaths stores entries in `%LOCALAPPDATA%\zoppa_software\ZoppaPaths\paths.txt`. If the file has yet to be created, zpaths starts with an empty list. If a permissions or I/O error prevents startup from reading the data, zpaths prints the error and exits with code `2`.
