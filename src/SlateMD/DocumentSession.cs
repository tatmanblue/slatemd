using System.Text;
using AvaloniaEdit.Document;

namespace SlateMD;

internal enum DocumentMode { Read, Source, Split }

internal sealed class DocumentSession(MarkdownFile? file = null)
{
    public TextDocument Buffer { get; } = new(file?.Source ?? "");
    public MarkdownFile? Saved { get; private set; } = file;
    public string? Path => Saved?.FilePath;
    public string Name => Path is null ? "Untitled.md" : System.IO.Path.GetFileName(Path);
    public bool IsReadOnly => Saved?.IsReadOnly ?? false;
    public bool IsDirty => Buffer.TextLength != (Saved?.Source.Length ?? 0) || Buffer.Text != (Saved?.Source ?? "");
    public string EncodingName => (Saved?.Encoding ?? MarkdownFile.DefaultEncoding) switch
    {
        UTF8Encoding utf8 => utf8.Preamble.IsEmpty ? "UTF-8" : "UTF-8 BOM",
        Encoding encoding => encoding.WebName.ToUpperInvariant()
    };

    public string NewLineName
    {
        get
        {
            DocumentLine line = Buffer.GetLineByNumber(1);
            string ending = line.DelimiterLength == 0
                ? Environment.NewLine : Buffer.GetText(line.EndOffset, line.DelimiterLength);
            return ending switch { "\r\n" => "CRLF", "\r" => "CR", _ => "LF" };
        }
    }

    public async Task SaveAsync(string target, bool overwriteChanges = false)
    {
        Saved = await MarkdownFile.WriteAsync(target, Buffer.Text, Saved, overwriteChanges);
    }
}
