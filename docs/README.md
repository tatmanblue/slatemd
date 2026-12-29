# SlateMD

SlateMD is a Markdown editor and viewer for Windows, macOS and Linux. It uses Avalonia, AvaloniaEdit and Markdig.

| Slate Light (default) | Slate Dark |
| --- | --- |
| ![Light theme with source and preview side by side](SlateMD.png) | ![Dark theme with source and preview side by side](SlateMD-Dark.png) |

Use the half-filled circle beside **Split** to choose **Slate Light**, **Slate Dark**, or the original **Indigo** palette. The theme changes immediately across all three modes. SlateMD remembers your choice when you close the app.

## Editing a document

Choose **New** or **Open**, or drop a Markdown file onto the window. The bundled [welcome guide](Welcome.md) is read-only. Use **Save as…** to work on your own copy.

| Mode | Shortcut | What you can do |
| --- | --- | --- |
| Read | Ctrl/Cmd + 1 | Browse the rendered document and select text. |
| Source | Ctrl/Cmd + 2 | Edit the original Markdown with syntax highlighting, undo and redo. |
| Split | Ctrl/Cmd + 3 | Edit beside a preview that updates after a 300 ms pause. Drag the divider to resize the panes. |

Select a heading in the outline to navigate. Split scrolling follows the relative position in each pane, so long code blocks and tables can cause some drift. The editor toolbar has formatting, find and replace, font, line number and word wrap controls. Use the footer to adjust zoom. SlateMD remembers layout preferences in `SlateMD/settings.json` under your account's local application data directory.

**Save** writes the source text with its original encoding and line endings. Supported inputs include UTF-8 with or without a byte order mark and UTF-16 or UTF-32 with one. New documents use UTF-8 without a byte order mark. Existing mixed line endings are retained. Markdown formatting is never regenerated from the preview.

Changes stay in memory until you save. When closing, opening, reloading or starting a new file, you can save, discard changes or cancel. SlateMD checks for external edits when the window regains focus and before replacing the original file. If a conflict occurs you can keep both versions with **Save a copy**. Read-only files and symbolic links require saving under another name.

## Install as a desktop app

Install the .NET 11 SDK to build from source. From the repository root, run the following command in **Git Bash** on Windows or **Terminal** on macOS. Both platforms use the same Bash installer.

```bash
bash scripts/install.sh
```

| Platform | Install location | How to launch |
| --- | --- | --- |
| Windows | `%LOCALAPPDATA%\Programs\SlateMD` | Search for **SlateMD** in the Start menu |
| macOS | `~/Applications/SlateMD.app` | Press **Command+Space** and type **SlateMD**, or open it in your home folder's Applications directory in Finder |

The installer selects the current architecture and publishes a self-contained Release build. It runs under your account and leaves your default Markdown app unchanged. Windows uses the `create-shortcut` tool included with Git for Windows. On macOS the installer applies a local ad hoc signature to the app bundle. The bundle is intended for local use and hasn't been notarized by Apple.

To install a build you already have in `artifacts/<runtime>/`, use `bash scripts/install.sh --no-build`. This skips the SDK step. Keep the repository's scripts and `src/SlateMD/Assets/` alongside the artifacts.

**Update** by closing SlateMD and rerunning the installer. It replaces the installed app directory, so keep your own documents elsewhere. If you installed an earlier version, run the installer again to register the file types.

### If SlateMD is missing from Spotlight

The Mac installer asks Spotlight to index the installed app and checks for it for a few seconds. You can launch SlateMD immediately from Terminal.

```bash
open "$HOME/Applications/SlateMD.app"
```

If Terminal says the app does not exist, rerun `bash scripts/install.sh` from the repository root and check the output for a build or signing error. If the app opens, allow time for indexing. If it still doesn't appear, check **System Settings → Spotlight** for app results and [Search Privacy exclusions](https://support.apple.com/guide/mac-help/mchl1bb43b84/mac) covering your home folder or its Applications folder. The installer leaves your Spotlight settings unchanged.

### Open Markdown files from Explorer or Finder

The installer offers SlateMD for `.md`, `.markdown`, `.mdown` and `.mkd` files. It leaves your current default app choice alone, including during updates. Running or publishing a standalone build does not register it.

| Platform | Open once | Set or change the default |
| --- | --- | --- |
| Windows | Right-click a file and choose **Open with → SlateMD**. If asked, choose **Just once**. | Go to **Settings → Apps → Default apps**, search for the extension (such as `.md`) and choose your preferred app. Repeat for each extension you want to change. |
| macOS | In Finder, Control-click a file and choose **Open With → SlateMD**. | Select the file in Finder, press **Command+I**, choose your preferred app under **Open with** and click **Change All**. This applies to files of the same type. |

You can change your mind at any time using the same steps. See [Windows default apps](https://support.microsoft.com/en-us/windows/apps/change-default-apps-in-windows) and [choosing an app on Mac](https://support.apple.com/guide/mac-help/mh35597/mac).

Files opened from the desktop get their own windows. A Finder request can reuse the welcome window or bring an existing document forward. Unsaved edits stay in the original window.

### Uninstall

If SlateMD is your default and you want a particular replacement, select that app first. Close SlateMD.

- **Windows** — In Git Bash, run the following command before deleting the installed folder. It removes SlateMD's registration for your account. Delete the SlateMD shortcut from the Start menu as well. Press Win+R and enter `shell:programs` to find it.

  ```bash
  "$(cygpath -u "$LOCALAPPDATA")/Programs/SlateMD/SlateMD.exe" --unregister-file-types
  ```

- **macOS** — Move `~/Applications/SlateMD.app` to the Trash.

## Run from source

Install the .NET 11 SDK. Run these commands from the repository root.

```sh
dotnet build src/SlateMD.slnx
dotnet run --project src/SlateMD
```

The default document is the [welcome guide](Welcome.md). Use **Open**, drop a file onto the window, or pass a path at startup.

```sh
dotnet run --project src/SlateMD -- "docs/README.md"
```

To protect a file throughout the session, pass `--read-only`. You can still view the source or save a copy.

```sh
dotnet run --project src/SlateMD -- --read-only "docs/README.md"
```

## Markdown support

- Headings with a navigable outline, paragraphs, emphasis, strikethrough and quotes
- Ordered, unordered and task lists with read-only checkboxes
- Pipe tables, inline code and code blocks
- Same-document heading links and HTTP or HTTPS links that open in the default browser

Raw HTML appears as text. Images display their alternative text. SlateMD does not fetch embedded resources or follow links to other local files.

## Build and test

The solution and both projects live in `src/`. The build selects the latest stable C# version supported by the SDK. Use explicit local types, omit leading underscores on members and use `SNAKE_UPPER_CASE` for static, constant and readonly value-type data.

```sh
dotnet test src/SlateMD.slnx --configuration Release
```

The tests cover file preservation, conflict handling, keyboard input, editing, rendering and navigation using Avalonia's headless platform.

## Publish

To build without installing, pass one or more space-separated runtime identifiers. Each published folder under `artifacts/` includes its own .NET runtime.

```bash
bash scripts/publish.sh win-x64 osx-arm64 osx-x64 linux-x64
```

You can also publish one runtime directly with the .NET CLI.

```sh
dotnet publish src/SlateMD -c Release -r osx-arm64 --self-contained true -o artifacts/osx-arm64
```

| Target | Runtime | Executable |
| --- | --- | --- |
| Windows x64 | `win-x64` | `SlateMD.exe` |
| Windows Arm64 | `win-arm64` | `SlateMD.exe` |
| Apple Silicon | `osx-arm64` | `SlateMD` |
| Intel Mac | `osx-x64` | `SlateMD` |
| Linux x64 | `linux-x64` | `SlateMD` |

Keep the published folder together. To launch directly on macOS or Linux, run `./SlateMD` from that folder. If copying from Windows removed execute permissions, run `chmod +x SlateMD` first. The install script sets this permission when creating a Mac app.
