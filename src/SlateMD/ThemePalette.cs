using Avalonia.Controls;
using Avalonia.Media;

namespace SlateMD;

internal enum ColorTheme { SlateLight, SlateDark, Indigo }

internal sealed class ThemePalette(IResourceDictionary resources)
{
    public SolidColorBrush this[string name] => (SolidColorBrush)resources[name]!;

    public void Apply(ColorTheme theme)
    {
        // Keep the same brushes on existing Markdown elements when the theme changes.
        void Set(string name, string light, string dark, string indigo)
        {
            Color color = Color.Parse(theme switch
            {
                ColorTheme.SlateDark => dark,
                ColorTheme.Indigo => indigo,
                _ => light
            });
            if (resources.TryGetValue(name, out object? existing) && existing is SolidColorBrush brush)
            {
                brush.Color = color;
            }
            else
            {
                resources[name] = new SolidColorBrush(color);
            }
        }

        Set("Paper",          "#FFFFFF", "#1C242D", "#FFFFFF");
        Set("Panel",          "#EDF2F5", "#161D25", "#F7F8FC");
        Set("Toolbar",        "#F6F8FA", "#202A35", "#FAFBFE");
        Set("SourcePaper",    "#F9FBFC", "#19212A", "#FBFCFF");
        Set("Rule",           "#D3DDE4", "#384754", "#DFE4ED");
        Set("Ink",            "#1C2C39", "#EFF5FA", "#19243B");
        Set("Body",           "#344854", "#D0DDE6", "#38465D");
        Set("ControlText",    "#425868", "#CCD8E1", "#47536A");
        Set("Muted",          "#526878", "#A6B9C9", "#596982");
        Set("LineNumbers",    "#586F7F", "#91A7B9", "#63718A");
        Set("Disabled",       "#7A8A95", "#8394A4", "#8993A5");
        Set("ModeTrack",      "#E7EDF1", "#111820", "#EEF0F7");
        Set("Hover",          "#DFE8EE", "#32414F", "#E9EDF5");
        Set("Primary",        "#35576C", "#9BC9DB", "#4F50CD");
        Set("PrimaryHover",   "#27485C", "#BCDFEC", "#4041B6");
        Set("OnPrimary",      "#FFFFFF", "#102733", "#FFFFFF");
        Set("LogoMiddle",     "#7295A7", "#608CA3", "#7E84EA");
        Set("LogoBase",       "#B2C9D3", "#39576B", "#ADB3FA");
        Set("Selected",       "#D3E4ED", "#304756", "#E6E7FF");
        Set("SelectedText",   "#244F65", "#B2E4F6", "#4141B5");
        Set("Accent",         "#126575", "#86D6DA", "#4F50CD");
        Set("QuotePaper",     "#EAF4F5", "#243A42", "#F1F2FF");
        Set("CodePaper",      "#223542", "#10161D", "#19243B");
        Set("CodeText",       "#F1F7FB", "#DFEBF4", "#FFFFFF");
        Set("TextSelection",  "#BDDCEB", "#3C6076", "#CCD3FF");
        Set("SourceHeading",  "#295C7C", "#9DD6FA", "#4845BB");
        Set("SourceQuote",    "#346E65", "#8ACFBD", "#507775");
        Set("SourceLink",     "#086776", "#80D6DA", "#2D62A6");
        Set("SourceCode",     "#8A435F", "#EEABC8", "#964571");
        Set("ErrorPaper",     "#FFF1E8", "#442E29", "#FFF1E8");
        Set("ErrorText",      "#923812", "#FFC1A4", "#923812");
    }
}
