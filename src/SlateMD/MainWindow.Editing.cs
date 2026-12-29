using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.Document;
using Markdig.Syntax;

namespace SlateMD;

public sealed partial class MainWindow
{
    private void HandleShortcut(object? sender, KeyEventArgs e)
    {
        if (!busy && !Editor.IsReadOnly && Editor.TextArea.IsFocused &&
            e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && ContinueList())
        {
            e.Handled = true;
            return;
        }

        KeyModifiers command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (busy || !e.KeyModifiers.HasFlag(command))
        {
            return;
        }
        switch (e.Key)
        {
            case Key.N: NewDocument(this, e); break;
            case Key.S when e.KeyModifiers.HasFlag(KeyModifiers.Shift): SaveAs(this, e); break;
            case Key.S: Save(this, e); break;
            case Key.D1: SetMode(DocumentMode.Read); break;
            case Key.D2: SetMode(DocumentMode.Source); break;
            case Key.D3: SetMode(DocumentMode.Split); break;
            case Key.B when !Editor.IsReadOnly && Editor.TextArea.IsFocused: ApplyFormat("**"); break;
            case Key.I when !Editor.IsReadOnly && Editor.TextArea.IsFocused: ApplyFormat("*"); break;
            case Key.K when !Editor.IsReadOnly && Editor.TextArea.IsFocused: ApplyFormat("link"); break;
            case Key.F when Editor.IsVisible:
                FindText(e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? ReplaceButton : null, e);
                break;
            case Key.H when Editor.IsVisible && !OperatingSystem.IsMacOS(): FindText(ReplaceButton, e); break;
            case Key.O: ChooseFile(this, e); break;
            case Key.R: Reload(this, e); break;
            case Key.OemPlus or Key.Add: ZoomIn(this, e); break;
            case Key.OemMinus or Key.Subtract: ZoomOut(this, e); break;
            case Key.D0 or Key.NumPad0: ResetZoom(this, e); break;
            default: return;
        }
        e.Handled = true;
    }

    private void ToggleWrap(object? sender, RoutedEventArgs e)
    {
        Editor.WordWrap = !Editor.WordWrap;
        UpdateStatus();
    }

    private void ToggleNumbers(object? sender, RoutedEventArgs e)
    {
        Editor.ShowLineNumbers = !Editor.ShowLineNumbers;
        UpdateStatus();
    }

    private void ToggleFont(object? sender, RoutedEventArgs e)
    {
        Editor.FontFamily = Editor.FontFamily == sourceFont ? FontFamily : sourceFont;
        UpdateStatus();
    }

    private void Undo(object? sender, RoutedEventArgs e) => Editor.Undo();
    private void Redo(object? sender, RoutedEventArgs e) => Editor.Redo();
    private void FindText(object? sender, RoutedEventArgs e)
    {
        Editor.SearchPanel.Open();
        Editor.SearchPanel.IsReplaceMode = sender == ReplaceButton && !Editor.IsReadOnly;
        if (Editor.SelectionLength > 0 && !Editor.SelectedText.Contains('\n'))
        {
            Editor.SearchPanel.SearchPattern = Editor.SelectedText;
        }
        Editor.SearchPanel.Reactivate();
    }

    private void Format(object? sender, RoutedEventArgs e) => ApplyFormat((string)((Button)sender!).Tag!);

    internal void ApplyFormat(string tag)
    {
        if (Editor.IsReadOnly)
        {
            return;
        }
        string prefix = tag switch { "link" => "[", "code" => "`", _ => tag };
        string suffix = tag == "link" ? "](https://)" : prefix;
        int start = Editor.SelectionStart;
        string selection = Editor.SelectedText;
        Editor.Document.Replace(start, Editor.SelectionLength, prefix + selection + suffix);
        if (tag == "link" && selection.Length > 0)
        {
            Editor.Select(start + selection.Length + 3, "https://".Length);
        }
        else
        {
            Editor.Select(start + prefix.Length, selection.Length);
        }
        Editor.TextArea.Focus();
    }

    private static readonly Regex listItem = new(
        @"^(?<indent> {0,3})(?<marker>[-+*]|[0-9]{1,9}[.)])[ \t]+(?<task>\[[ xX]\][ \t]+)?(?<body>.*)$",
        RegexOptions.CultureInvariant);

    private bool ContinueList()
    {
        TextDocument document = Editor.Document;
        DocumentLine line = document.GetLineByOffset(Editor.CaretOffset);
        if (Editor.SelectionLength != 0 || Editor.CaretOffset != line.EndOffset)
        {
            return false;
        }

        Match item = listItem.Match(document.GetText(line));
        if (!item.Success || !MarkdownFile.Parse(document.Text).Descendants<ListItemBlock>()
            .Any(block => block.Line == line.LineNumber - 1))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(item.Groups["body"].Value))
        {
            document.Remove(line.Offset, line.Length);
            return true;
        }

        string marker = item.Groups["marker"].Value;
        if (marker.Length > 1)
        {
            int next = int.Parse(marker[..^1], CultureInfo.InvariantCulture) + 1;
            marker = next.ToString(CultureInfo.InvariantCulture) + marker[^1];
        }

        string task = item.Groups["task"].Success ? "[ ] " : "";
        string newline = TextUtilities.GetNewLineFromDocument(document, line.LineNumber);
        string continuation = newline + item.Groups["indent"].Value + marker + " " + task;
        int offset = Editor.CaretOffset;
        document.Insert(offset, continuation);
        Editor.CaretOffset = offset + continuation.Length;
        Editor.TextArea.Caret.BringCaretToView();
        return true;
    }
}
