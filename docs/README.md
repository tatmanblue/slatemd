# SlateMD

SlateMD opens local Markdown files in a read-only desktop window on Windows, macOS and Linux. It uses Avalonia for the interface and Markdig for parsing.

![The document outline and reading area in SlateMD](SlateMD.png)

## Run from source

Install the .NET 11 SDK. Run these commands from the repository root.

```sh
dotnet build src/SlateMD.slnx
dotnet run --project src/SlateMD
```

The default document is the [welcome guide](Welcome.md). Use **Open file**, drop a file onto the window, or pass a path at startup.

```sh
dotnet run --project src/SlateMD -- "docs/README.md"
```

SlateMD reads a snapshot and closes the file. Select text to copy it. Use **Reload** to see edits saved by another application. A failed reload leaves the previous document on screen.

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

The tests cover file access, rendering and navigation using Avalonia's headless platform.

## Publish

The PowerShell script creates a self-contained folder under `artifacts/` for each requested runtime. The target computer does not need a separate .NET installation.

```powershell
./scripts/Publish.ps1 -Runtime win-x64,osx-arm64,osx-x64,linux-x64
```

You can also publish one runtime directly with the .NET CLI.

```sh
dotnet publish src/SlateMD -c Release -r osx-arm64 --self-contained true -o artifacts/osx-arm64
```

| Target | Runtime | Executable |
| --- | --- | --- |
| Windows x64 | `win-x64` | `SlateMD.exe` |
| Apple Silicon | `osx-arm64` | `SlateMD` |
| Intel Mac | `osx-x64` | `SlateMD` |
| Linux x64 | `linux-x64` | `SlateMD` |

Keep the published folder together. On macOS or Linux, run `./SlateMD` from that folder. If copying from Windows removed execute permissions, run `chmod +x SlateMD` first. These are unpackaged builds. The script does not create an installer or signed macOS app bundle.
