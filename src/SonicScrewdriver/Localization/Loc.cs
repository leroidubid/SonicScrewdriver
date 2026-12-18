using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;

namespace SonicScrewdriver.Localization;

/// <summary>
/// Looks text up by its English wording: English is the source and the fallback, so a string with no French entry shows as written.
/// The language is chosen once at startup (<see cref="Init"/>) from the Language setting; "auto" follows the Windows display language.
/// </summary>
public static class Loc
{
    private static string _language = "en";
    private static readonly AsyncLocal<string?> Override = new();

    /// <summary>"en" or "fr".</summary>
    public static string Language => Override.Value ?? _language;

    public static bool IsFrench => Language == "fr";

    /// <summary>"auto" (or anything unknown) follows <paramref name="windowsLanguage"/> (two letters); "en" and "fr" are taken as they are.</summary>
    public static string Resolve(string? setting, string? windowsLanguage)
    {
        var s = (setting ?? "").Trim().ToLowerInvariant();
        if (s is "en" or "fr") return s;
        return string.Equals(windowsLanguage, "fr", StringComparison.OrdinalIgnoreCase) ? "fr" : "en";
    }

    public static void Init(string? setting) =>
        _language = Resolve(setting, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    /// <summary>Forces a language for the current logical call context (tests).</summary>
    public static IDisposable Use(string language)
    {
        var before = Override.Value;
        Override.Value = Resolve(language, null);
        return new Restore(before);
    }

    private sealed class Restore(string? before) : IDisposable
    {
        public void Dispose() => Override.Value = before;
    }

    /// <summary>The text in the current language (the English text itself when there is no French entry).</summary>
    public static string T(string english) =>
        IsFrench && French.Map.TryGetValue(english, out var french) ? french : english;

    /// <summary>Like <see cref="T"/>, then <see cref="string.Format(string, object[])"/> with the arguments.</summary>
    public static string F(string english, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(english), args);

    /// <summary>True when the text needs no entry: no letter at all, or a word that reads the same in French.</summary>
    public static bool IsExempt(string english) => !english.Any(char.IsLetter) || French.Verbatim.Contains(english);

    /// <summary>
    /// Translates the texts of a window (or any element) once it is built: TextBlock text, button and checkbox content,
    /// headers, tool tips and the window title. A value that is bound, or has no entry, is left alone. No-op in English.
    /// Elements created later (data templates) use <see cref="LocalizeExtension"/> instead.
    /// </summary>
    public static void Translate(DependencyObject root)
    {
        if (!IsFrench) return;
        Visit(root);
    }

    private static void Visit(DependencyObject d)
    {
        switch (d)
        {
            case TextBlock tb when tb.Inlines.Count <= 1 && !BindingOperations.IsDataBound(tb, TextBlock.TextProperty):
                if (Changed(tb.Text) is { } text) tb.Text = text;
                break;
            case Window w:
                if (Changed(w.Title) is { } title) w.Title = title;
                break;
            case HeaderedContentControl h when h.Header is string header && !BindingOperations.IsDataBound(h, HeaderedContentControl.HeaderProperty):
                if (Changed(header) is { } translated) h.Header = translated;
                break;
        }
        if (d is ContentControl c && c.Content is string content && !BindingOperations.IsDataBound(c, ContentControl.ContentProperty))
            if (Changed(content) is { } text2) c.Content = text2;
        if (d is FrameworkElement { ToolTip: string tip } fe)
            if (Changed(tip) is { } tip2) fe.ToolTip = tip2;
        foreach (var child in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) Visit(child);
    }

    private static string? Changed(string? english) =>
        !string.IsNullOrEmpty(english) && French.Map.TryGetValue(english, out var french) && french != english ? french : null;
}

/// <summary>XAML: <c>ToolTip="{loc:Localize Remove}"</c>. For text inside data templates, which <see cref="Loc.Translate"/> cannot reach.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocalizeExtension : MarkupExtension
{
    public LocalizeExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
