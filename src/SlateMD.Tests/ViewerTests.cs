using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Markdig.Syntax;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(SlateMD.Tests.TestApp))]

namespace SlateMD.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().WithInterFont().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class ViewerTests
{
    [Fact]
    public async Task ReadingAllowsOtherReadersAndDoesNotModifyFile()
    {
        string path = Path.GetTempFileName();
        try
        {
            CancellationToken token = TestContext.Current.CancellationToken;
            await File.WriteAllTextAsync(path, "# Résumé\n\nHello, 世界!", token);
            DateTime modified = File.GetLastWriteTimeUtc(path);
            await using FileStream shared = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            MarkdownFile result = await MarkdownFile.OpenAsync(path, token);
            Assert.IsType<HeadingBlock>(MarkdownFile.Parse(result.Source)[0]);
            Assert.Equal("# Résumé\n\nHello, 世界!", await File.ReadAllTextAsync(path, token));
            Assert.Equal(modified, File.GetLastWriteTimeUtc(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task WelcomeGuideIsSelectableAndNavigable()
    {
        MainWindow window = new();
        window.Show();
        try
        {
            await window.InitialLoad;
            using WriteableBitmap? frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            Assert.False(window.ErrorPanel.IsVisible);
            Assert.Equal("Welcome.md", window.FileLabel.Text);
            Assert.Equal(8, window.Outline.Children.Count);
            SelectableTextBlock title = window.Page.GetVisualDescendants().OfType<SelectableTextBlock>().First();
            title.SelectAll();
            Assert.Equal("Welcome to SlateMD", title.SelectedText);
            title.ClearSelection();
            Assert.Empty(window.Page.GetVisualDescendants().OfType<TextBox>());
            Button button = Assert.IsType<Button>(window.Outline.Children[2]);
            Point click = button.TranslatePoint(new Point(15, 15), window)!.Value;
            window.MouseDown(click, MouseButton.Left);
            window.MouseUp(click, MouseButton.Left);
            window.UpdateLayout();
            Assert.True(window.Reader.Offset.Y > 0);
            Assert.Contains("current", button.Classes);
            window.Reader.ScrollToEnd();
            window.UpdateLayout();
            SelectableTextBlock links = window.Page.GetVisualDescendants().OfType<SelectableTextBlock>()
                .Single(text => text.Inlines?.Text?.StartsWith("Follow a heading") == true);
            int position = links.Inlines!.Text!.IndexOf("return", StringComparison.Ordinal);
            Point link = links.TranslatePoint(links.TextLayout.HitTestTextPosition(position + 1).Center, window)!.Value;
            window.MouseDown(link, MouseButton.Left);
            window.MouseUp(link, MouseButton.Left);
            window.UpdateLayout();
            Assert.False(window.ErrorPanel.IsVisible, window.ErrorMessage.Text);
            Assert.Equal(0, window.Reader.Offset.Y);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task NarrowWindowAndKeyboardZoomKeepTheDocumentVisible()
    {
        MainWindow window = new() { Width = 655 };
        window.Show();
        try
        {
            await window.InitialLoad;
            Assert.False(window.Sidebar.IsVisible);
            RawInputModifiers command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
            window.ZoomInButton.Focus();
            window.KeyPressQwerty(PhysicalKey.Equal, command);
            Assert.Equal("110%", window.ZoomLabel.Content);
            Assert.True(window.Page.Bounds.Width > 0);
            window.KeyPressQwerty(PhysicalKey.Digit0, command);
            Assert.Equal("100%", window.ZoomLabel.Content);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task EmptyDocumentAndBinaryInputHaveClearFeedback()
    {
        string path = Path.GetTempFileName();
        MainWindow window = new(path);
        window.Show();
        try
        {
            await window.InitialLoad;
            Assert.False(window.ErrorPanel.IsVisible);
            Assert.Contains(window.Page.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "This document is empty.");
            await File.WriteAllBytesAsync(path, new byte[] { 1, 0, 2 }, TestContext.Current.CancellationToken);
            await window.OpenAsync(path);
            Assert.True(window.ErrorPanel.IsVisible);
            Assert.Contains("Markdown text file", window.ErrorMessage.Text);
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task ReloadReplacesOutlineAndErrorsKeepLastDocument()
    {
        string path = Path.GetTempFileName();
        MainWindow window = new(path);
        try
        {
            await File.WriteAllTextAsync(path, "# One\n\n## Two", TestContext.Current.CancellationToken);
            window.Show();
            await window.InitialLoad;
            Assert.Equal(2, window.Outline.Children.Count);
            await File.WriteAllTextAsync(path, "# **Updated**", TestContext.Current.CancellationToken);
            await window.OpenAsync(path);
            Button section = Assert.IsType<Button>(Assert.Single(window.Outline.Children));
            Assert.Equal("Updated", Assert.IsType<TextBlock>(section.Content).Text);
            File.Delete(path);
            await window.OpenAsync(path);
            Assert.True(window.ErrorPanel.IsVisible);
            Assert.Same(section, Assert.Single(window.Outline.Children));
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    }
}
