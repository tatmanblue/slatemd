using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Inline = Markdig.Syntax.Inlines.Inline;
using Table = Markdig.Extensions.Tables.Table;

namespace SlateMD;

internal sealed record Section(int Level, string Title, string? Anchor, Control Heading, int Line);

internal sealed class MarkdownView(Action<string> followLink, ThemePalette palette)
{
    private static readonly FontFamily monospace = new("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, monospace");
    private static readonly Cursor linkCursor = new(StandardCursorType.Hand);
    private static readonly Cursor textCursor = new(StandardCursorType.Ibeam);

    public List<Section> Sections { get; } = [];

    public void CollectHeadings(MarkdownDocument document)
    {
        foreach (HeadingBlock block in document.Descendants<HeadingBlock>())
        {
            Heading(block, false);
        }
    }

    public Control Render(MarkdownDocument document)
    {
        StackPanel page = Blocks(document);
        if (page.Children.Count == 0)
        {
            page.Children.Add(new TextBlock { Text = "This document is empty.", Foreground = palette["Body"] });
        }
        return page;
    }

    private StackPanel Blocks(ContainerBlock container, double spacing = 15)
    {
        StackPanel panel = new() { Spacing = spacing };
        foreach (Block block in container)
        {
            Control? element = block switch
            {
                HeadingBlock heading => Heading(heading, panel.Children.Count == 0),
                CodeBlock code => Code(code),
                QuoteBlock quote => new Border
                {
                    Background = palette["QuotePaper"], BorderBrush = palette["Accent"], BorderThickness = new Thickness(3, 0, 0, 0),
                    CornerRadius = new CornerRadius(2, 8, 8, 2), Padding = new Thickness(18, 13),
                    Child = Blocks(quote)
                },
                ThematicBreakBlock => new Border { Background = palette["Rule"], Height = 1 },
                ListBlock list => List(list),
                Table table => TableView(table),
                ContainerBlock nested => Blocks(nested),
                LeafBlock { Inline: { } content } => Paragraph(content),
                _ => null
            };
            if (element is not null)
            {
                panel.Children.Add(element);
            }
        }
        return panel;
    }

    private Control Heading(HeadingBlock block, bool first)
    {
        SelectableTextBlock title = Paragraph(block.Inline);
        title.FontSize = block.Level switch { 1 => 35, 2 => 24, 3 => 20, _ => 17 };
        title.LineHeight = title.FontSize * 1.28;
        title.LetterSpacing = -0.45;
        title.FontWeight = FontWeight.Bold;
        title.Foreground = palette["Ink"];
        title.Margin = new Thickness(0, first ? 0 : 14, 0, 0);
        Sections.Add(new Section(block.Level, title.Inlines?.Text ?? "", block.GetAttributes().Id, title, block.Line + 1));
        return title;
    }

    private Border Code(CodeBlock code) => new()
    {
        Background = palette["CodePaper"], CornerRadius = new CornerRadius(9), Padding = new Thickness(20, 16),
        Child = new SelectableTextBlock
        {
            Text = code.Lines.ToString(), Foreground = palette["CodeText"], FontFamily = monospace,
            FontSize = 14, LineHeight = 23, TextWrapping = TextWrapping.Wrap
        }
    };

    private StackPanel List(ListBlock list)
    {
        StackPanel items = new() { Spacing = 6 };
        int.TryParse(list.OrderedStart, CultureInfo.InvariantCulture, out int number);
        foreach (ListItemBlock item in list.OfType<ListItemBlock>())
        {
            DockPanel row = new();
            TaskList? task = (item.FirstOrDefault() as ParagraphBlock)?.Inline?.FirstChild as TaskList;
            row.Children.Add(task is not null ? TaskMarker(task.Checked) : new TextBlock
            {
                Text = list.IsOrdered ? $"{number++}." : "•",
                FontSize = 16, LineHeight = 26, Foreground = palette["Accent"], MinWidth = 26,
                Margin = new Thickness(0, 0, 4, 0), TextAlignment = TextAlignment.Center
            });
            row.Children.Add(Blocks(item, 6));
            items.Children.Add(row);
        }
        return items;
    }

    private Border TaskMarker(bool complete)
    {
        Border marker = new()
        {
            Width = 15, Height = 15, Margin = new Thickness(6, 6, 9, 0), VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), BorderBrush = palette["Primary"],
            Background = complete ? palette["Primary"] : Brushes.Transparent
        };
        if (complete)
        {
            marker.Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M2,6 L5,9 L11,3"), Stroke = palette["OnPrimary"], StrokeThickness = 1.6
            };
        }
        Avalonia.Automation.AutomationProperties.SetName(marker, complete ? "Completed" : "Incomplete");
        return marker;
    }

    private ScrollViewer TableView(Table table)
    {
        Grid grid = new();
        int columns = Math.Max(table.ColumnDefinitions.Count, table.OfType<TableRow>().Max(row => row.Count));
        for (int index = 0; index < columns; index++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star) { MinWidth = 108 });
        }

        foreach (TableRow row in table.OfType<TableRow>())
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int column = 0;
            foreach (TableCell cell in row.OfType<TableCell>())
            {
                StackPanel content = Blocks(cell, 4);
                foreach (TextBlock text in content.Children.OfType<TextBlock>())
                {
                    text.FontSize = 14;
                    text.LineHeight = 21;
                    text.FontWeight = row.IsHeader ? FontWeight.SemiBold : FontWeight.Normal;
                    text.TextAlignment = table.ColumnDefinitions.ElementAtOrDefault(column)?.Alignment switch
                    {
                        TableColumnAlign.Center => TextAlignment.Center,
                        TableColumnAlign.Right => TextAlignment.Right,
                        _ => TextAlignment.Left
                    };
                }
                Border box = new()
                {
                    Background = row.IsHeader ? palette["Panel"] : palette["Paper"],
                    BorderBrush = palette["Rule"],
                    BorderThickness = new Thickness(column == 0 ? 0 : 1, grid.RowDefinitions.Count == 1 ? 0 : 1, 0, 0),
                    Padding = new Thickness(14, 9), Child = content
                };
                Grid.SetColumn(box, column++);
                Grid.SetRow(box, grid.RowDefinitions.Count - 1);
                grid.Children.Add(box);
            }
        }
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new Border
            {
                BorderBrush = palette["Rule"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                ClipToBounds = true, Child = grid
            }
        };
    }

    private SelectableTextBlock Paragraph(ContainerInline? content)
    {
        SelectableTextBlock text = new()
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 16, LineHeight = 26, Foreground = palette["Body"]
        };
        if (content is null)
        {
            return text;
        }

        List<(int Start, int End, string Target)> links = [];
        int offset = 0;
        Append(content, text.Inlines!);
        if (links.Count > 0)
        {
            string? TargetAt(Point point)
            {
                Avalonia.Media.TextHitTestResult hit = text.TextLayout.HitTestPoint(point);
                return hit.IsInside
                    ? links.FirstOrDefault(link => hit.CharacterHit.FirstCharacterIndex >= link.Start
                        && hit.CharacterHit.FirstCharacterIndex < link.End).Target
                    : null;
            }

            text.PointerMoved += (_, e) =>
                text.Cursor = TargetAt(e.GetPosition(text)) is null ? textCursor : linkCursor;
            text.Tapped += (_, e) =>
            {
                if (TargetAt(e.GetPosition(text)) is string target)
                {
                    followLink(target);
                }
            };
        }

        return text;

        void Append(ContainerInline container, InlineCollection output)
        {
            foreach (Inline item in container)
            {
                if (item is ContainerInline nested)
                {
                    Span span = item switch
                    {
                        EmphasisInline { DelimiterChar: '~' } => new Span { TextDecorations = TextDecorations.Strikethrough },
                        EmphasisInline { DelimiterCount: 2 } => new Bold(),
                        EmphasisInline => new Italic(),
                        LinkInline { IsImage: true } => new Italic(),
                        LinkInline => new Underline { Foreground = palette["Accent"] },
                        _ => new Span()
                    };
                    int start = offset;
                    Append(nested, span.Inlines);
                    if (item is LinkInline { IsImage: false, Url: string url })
                    {
                        links.Add((start, offset, url));
                    }
                    output.Add(span);
                    continue;
                }

                string value = item switch
                {
                    LiteralInline literal => literal.Content.ToString(),
                    LineBreakInline lineBreak => lineBreak.IsHard ? "\n" : " ",
                    HtmlEntityInline entity => entity.Transcoded.ToString(),
                    CodeInline code => code.Content,
                    AutolinkInline link => link.Url,
                    _ => ""
                };
                Run run = new(value);
                if (item is CodeInline)
                {
                    run.FontFamily = monospace;
                    run.Background = palette["QuotePaper"];
                    run.Foreground = palette["Accent"];
                }
                if (item is AutolinkInline auto)
                {
                    run.Foreground = palette["Accent"];
                    run.TextDecorations = TextDecorations.Underline;
                    links.Add((offset, offset + value.Length, auto.Url));
                }
                output.Add(run);
                offset += value.Length;
            }
        }
    }
}
