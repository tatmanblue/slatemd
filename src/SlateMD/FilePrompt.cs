using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace SlateMD;

internal enum FileDecision { Cancel, Primary, Secondary }

internal static class FilePrompt
{
    public static Task<FileDecision> AskAsync(Window owner, string title, string message,
        string primary, string secondary)
    {
        Window prompt = new()
        {
            RequestedThemeVariant = owner.ActualThemeVariant,
            Title = "SlateMD", Width = 440, SizeToContent = SizeToContent.Height, CanResize = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        Button cancel = new() { Content = "Cancel", IsCancel = true };
        Button other = new() { Content = secondary };
        Button accept = new() { Content = primary, IsDefault = true, Classes = { "accent" } };
        cancel.Click += (_, _) => prompt.Close(FileDecision.Cancel);
        other.Click += (_, _) => prompt.Close(FileDecision.Secondary);
        accept.Click += (_, _) => prompt.Close(FileDecision.Primary);
        prompt.Content = new StackPanel
        {
            Margin = new Thickness(24), Spacing = 16,
            Children =
            {
                new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 10, Children = { other, cancel, accept }
                }
            }
        };
        return prompt.ShowDialog<FileDecision>(owner);
    }
}
