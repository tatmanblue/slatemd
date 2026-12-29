using System.Text;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Syntax;

namespace SlateMD;

internal sealed record MarkdownFile(string FilePath, string Source, Encoding Encoding, bool IsReadOnly)
{
    public static IReadOnlyList<string> Extensions { get; } = [".md", ".markdown", ".mdown", ".mkd"];

    private static readonly MarkdownPipeline pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UsePipeTables()
        .UseTaskLists()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
        .UseAutoLinks()
        .Build();

    public static string WelcomePath => Path.Combine(AppContext.BaseDirectory, "Welcome.md");
    public static MarkdownDocument Parse(string source) => Markdown.Parse(source, pipeline);

    // UTF-32 must precede UTF-16 because their little-endian byte order marks overlap.
    private static readonly Encoding[] encodings =
    [
        new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
        new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true),
        new UTF8Encoding(true, true), new UTF8Encoding(false, true)
    ];

    public static Encoding DefaultEncoding => encodings[^1];

    public static async Task<MarkdownFile> OpenAsync(string path, CancellationToken cancellationToken = default)
    {
        string fullPath = Path.GetFullPath(path);
        byte[] bytes = await ReadAsync(fullPath, cancellationToken);
        Encoding encoding = encodings.First(candidate => bytes.AsSpan().StartsWith(candidate.Preamble));
        string source;
        try
        {
            source = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Use UTF-8 or a Unicode file with a byte order mark.", exception);
        }
        if (source.Contains('\0'))
        {
            throw new InvalidDataException("Choose a Markdown text file.");
        }

        return new MarkdownFile(fullPath, source, encoding, IsProtected(fullPath));
    }

    private static async Task<byte[]> ReadAsync(string path, CancellationToken token)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, token);
        return bytes;
    }

    public static bool SamePath(string first, string second) =>
        string.Equals(first, second, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static bool IsProtected(string path)
    {
        FileInfo info = new(path);
        return SamePath(path, WelcomePath) || info.LinkTarget is not null || (info.Exists && info.IsReadOnly);
    }

    public async Task<bool> HasChangedAsync()
    {
        try
        {
            byte[] bytes = await ReadAsync(FilePath, CancellationToken.None);
            return !bytes.AsSpan().StartsWith(Encoding.Preamble)
                || !bytes.AsSpan(Encoding.Preamble.Length).SequenceEqual(Encoding.GetBytes(Source));
        }
        catch (FileNotFoundException)
        {
            return true;
        }
    }

    public static async Task<MarkdownFile> WriteAsync(string path, string source, MarkdownFile? original,
        bool overwriteChanges)
    {
        string target = Path.GetFullPath(path);
        bool sameFile = original is not null && SamePath(original.FilePath, target);
        if (IsProtected(target) || (sameFile && original!.IsReadOnly))
        {
            throw new UnauthorizedAccessException("This document is read-only. Save a copy under another name.");
        }

        Encoding encoding = original?.Encoding ?? DefaultEncoding;
        string temporary = Path.Combine(Path.GetDirectoryName(target)!, $".slatemd-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous))
            {
                if (!OperatingSystem.IsWindows() && File.Exists(target))
                {
                    File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
                }
                await using StreamWriter writer = new(stream, encoding);
                await writer.WriteAsync(source);
            }

            // Recheck after writing the temporary file. Never truncate the live document.
            bool exists = File.Exists(target);
            if (sameFile && !overwriteChanges && (!exists || await original!.HasChangedAsync()))
            {
                throw new FileChangedException();
            }
            if (exists)
            {
                File.Replace(temporary, target, null);
            }
            else
            {
                File.Move(temporary, target);
            }
        }
        finally
        {
            File.Delete(temporary);
        }
        return new MarkdownFile(target, source, encoding, false);
    }
}

internal sealed class FileChangedException : IOException;
