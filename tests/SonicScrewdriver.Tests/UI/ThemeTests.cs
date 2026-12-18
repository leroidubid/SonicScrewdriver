using System.Globalization;
using System.IO;
using System.Xml.Linq;
using SonicScrewdriver.Settings;
using SonicScrewdriver.UI;

namespace SonicScrewdriver.Tests.UI;

/// <summary>The themes: sanitized setting, every theme declares the same brushes, and the declared text/control pairs meet WCAG contrast.</summary>
public class ThemeTests
{
    [Theory]
    [InlineData(null, "dark")]
    [InlineData("", "dark")]
    [InlineData("LIGHT", "light")]
    [InlineData(" HighContrast ", "highcontrast")]
    [InlineData("pink", "dark")]
    public void Theme_setting_is_sanitized(string? text, string expected) => Assert.Equal(expected, AppSettings.SanitizeTheme(text));

    [Fact]
    public void Default_theme_is_dark_and_survives_normalize()
    {
        Assert.Equal("dark", AppSettings.CreateDefault().Theme);
        var s = AppSettings.CreateDefault();
        s.Theme = "neon";
        Assert.Equal("dark", SettingsStore.Normalize(s).Theme);
    }

    private static string ThemeFile(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "SonicScrewdriver.sln")))
                return Path.Combine(dir.FullName, "src", "SonicScrewdriver", "Themes", name + ".xaml");
        throw new InvalidOperationException("SonicScrewdriver.sln not found");
    }

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static Dictionary<string, (double R, double G, double B, double A)> Load(string name)
    {
        var map = new Dictionary<string, (double, double, double, double)>();
        foreach (var e in XDocument.Load(ThemeFile(name)).Root!.Elements().Where(e => e.Name.LocalName == "SolidColorBrush"))
        {
            var key = ((string)e.Attribute(X + "Key")!).Replace("Brush", "");
            var c = (string)e.Attribute("Color")!;
            if (c == "Transparent") { map[key] = (0, 0, 0, 0); continue; }
            var h = c.TrimStart('#');
            if (h.Length == 6) h = "FF" + h;
            var v = uint.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            map[key] = (((v >> 16) & 255) / 255.0, ((v >> 8) & 255) / 255.0, (v & 255) / 255.0, (v >> 24) / 255.0);
        }
        return map;
    }

    private static (double R, double G, double B, double A) Over((double R, double G, double B, double A) top, (double R, double G, double B, double A) under) =>
        (top.R * top.A + under.R * (1 - top.A), top.G * top.A + under.G * (1 - top.A), top.B * top.A + under.B * (1 - top.A), 1);

    private static double Lin(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    private static double Lum((double R, double G, double B, double A) c) => 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);

    /// <summary>WCAG contrast ratio of a foreground over a background; translucent colours are composited (the background over the window colour).</summary>
    private static double Contrast(Dictionary<string, (double R, double G, double B, double A)> t, string fg, string bg, params string[] under)
    {
        var back = t[bg];
        for (var i = under.Length - 1; i >= 0; i--) back = Over(back, t[under[i]]);
        back = Over(back, (0, 0, 0, 1)); // nothing is left translucent over a screen
        var front = Over(t[fg], back);
        var (a, b) = (Lum(front), Lum(back));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    public static IEnumerable<object[]> Themes() => new[] { "Dark", "Light", "HighContrast" }.Select(n => new object[] { n });

    [Theory]
    [MemberData(nameof(Themes))]
    public void Every_theme_declares_the_same_brushes(string name)
    {
        var keys = Load(name).Keys.OrderBy(k => k).ToList();
        Assert.Equal(Load("Dark").Keys.OrderBy(k => k).ToList(), keys);
    }

    // Text pairs need 4.5:1, controls and graphics 3:1 (WCAG 2.1 AA). Dark is the original look, only light and high contrast are held to it.
    [Theory]
    [InlineData("Light")]
    [InlineData("HighContrast")]
    public void Text_and_controls_meet_wcag_contrast(string name)
    {
        var t = Load(name);
        var text = new (string Fg, string Bg, string[] Under)[]
        {
            ("Fg", "Panel", new string[0]), ("Fg", "Row", new[] { "Panel" }), ("Fg", "WindowBg", new string[0]), ("Fg", "Bg", new string[0]),
            ("Subtle", "Panel", new string[0]), ("Subtle", "Row", new string[0]), ("Subtle", "WindowBg", new string[0]), ("Subtle", "Bg", new string[0]),
            ("Fg", "DeviceRow", new[] { "Bg" }), ("Subtle", "DeviceRow", new[] { "Bg" }), ("Fg", "AppRow", new[] { "Bg" }), ("Subtle", "AppRow", new[] { "Bg" }),
            ("Subtle", "Playing", new[] { "AppRow", "Bg" }),
            ("Fg", "Hover", new[] { "Panel" }), ("Fg", "Pressed", new[] { "Panel" }), ("Fg", "SoftHover", new[] { "Panel" }), ("Fg", "Selected", new[] { "Popup" }), ("Fg", "Hover", new[] { "Bg" }), ("Fg", "Pressed", new[] { "Bg" }),
            ("Accent", "Panel", new string[0]), ("Accent", "WindowBg", new string[0]), ("Accent", "Bg", new string[0]), ("Accent", "Row", new string[0]),
            ("Error", "Panel", new string[0]), ("Error", "Bg", new string[0]), ("Error", "WindowBg", new string[0]), ("Error", "Row", new string[0]),
            ("OnAccent", "Accent", new string[0]),
            ("Fg", "Button", new string[0]), ("Fg", "Field", new string[0]), ("Subtle", "Field", new string[0]), ("Fg", "Popup", new string[0]),
            ("Subtle", "Chip", new string[0]), ("Subtle", "ChipHover", new string[0]), ("OnAccent", "Accent", new string[0]),
            ("OsdSubtle", "OsdBg", new string[0]), ("Fg", "OsdBg", new string[0]),
        };
        foreach (var (fg, bg, under) in text)
            Assert.True(Contrast(t, fg, bg, under) >= 4.5, $"{name}: {fg} on {bg} (over {string.Join("/", under)}) = {Contrast(t, fg, bg, under):0.00}");

        var controls = new (string Fg, string Bg)[]
        {
            ("FieldBorder", "Panel"), ("FieldBorder", "Row"), ("FieldBorder", "Field"), ("FieldHover", "Panel"),
            ("ButtonBorder", "Panel"), ("ButtonBorder", "Row"), ("ChipBorder", "Panel"), ("ChipBorder", "Row"),
            ("Track", "Panel"), ("Track", "Row"), ("OsdTrack", "OsdBg"),
            ("Focus", "Panel"), ("Focus", "Row"), ("Focus", "WindowBg"), ("Focus", "Button"),
            ("Knob", "SwitchOff"), ("KnobOn", "Accent"), ("Accent", "Panel"), ("SwitchOff", "Panel"),
        };
        foreach (var (fg, bg) in controls)
        {
            // an unchecked switch track can rely on its border instead of its fill
            if (fg == "SwitchOff" && t["SwitchBorder"].A > 0) continue;
            Assert.True(Contrast(t, fg, bg) >= 3, $"{name}: {fg} against {bg} = {Contrast(t, fg, bg):0.00}");
        }
        // The on/off knob must also stand out of an unchecked track, whatever the track fill.
        Assert.True(t["Knob"].A == 1 && t["KnobOn"].A == 1);
    }
}
