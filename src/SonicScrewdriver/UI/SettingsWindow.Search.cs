using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.UI;

/// <summary>The matching rules of the settings search: no WPF here, so they can be tested alone.</summary>
internal static class SettingsSearch
{
    /// <summary>Lower case, no accent, ligatures spelled out, white space squeezed: "Réglé  À" becomes "regle a".</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var decomposed = text.ToLowerInvariant().Replace("œ", "oe").Replace("æ", "ae").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var space = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>An empty query matches everything. Otherwise every word of the query must appear somewhere in the texts.</summary>
    public static bool Matches(string? query, IEnumerable<string?> texts)
    {
        var words = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        var haystack = string.Join(' ', texts.Select(Normalize));
        return words.All(w => haystack.Contains(w, StringComparison.Ordinal));
    }
}

// Search box of the settings window: filters the cards of every tab by their texts. A card that matches is shown unfolded
// without touching the saved fold state (_collapsed); clearing the search puts the saved folds back.
public partial class SettingsWindow
{
    private readonly List<(Border Card, string Name, TabItem? Tab)> _cards = new();
    private readonly HashSet<string> _searchOpen = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<TabItem, TextBlock> _noResults = new();

    /// <summary>Remembers a card for the search (called by <see cref="InitCollapse"/>).</summary>
    private void RegisterCard(Border card, string name)
    {
        DependencyObject? p = card;
        while (p is not null and not TabItem) p = LogicalTreeHelper.GetParent(p);
        _cards.Add((card, name, p as TabItem));
    }

    private void InitSearch()
    {
        foreach (var tab in Tabs.Items.OfType<TabItem>())
        {
            if (tab.Content is not ScrollViewer { Content: Panel panel }) continue;
            var none = new TextBlock { Text = Loc.T("No results"), Style = (Style)FindResource("Hint"), Margin = new Thickness(4, 8, 0, 0), Visibility = Visibility.Collapsed };
            panel.Children.Insert(0, none);
            _noResults[tab] = none;
        }
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is KeyCaptureBox) return;
            FocusSearch();
            e.Handled = true;
        };
    }

    /// <summary>Puts the keyboard in the search box with its text selected (Ctrl+F).</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>The text of the search box (tests set it).</summary>
    public string SearchText
    {
        get => SearchBox.Text;
        set => SearchBox.Text = value;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplySearch();

    private void Advanced_Changed(object sender, RoutedEventArgs e) => ApplySearch();

    /// <summary>
    /// Cards that stay out of sight until "Advanced settings" is on (by their English title). The first run needs only the basic ones:
    /// shortcuts, microphone and relay, general. A search still finds and shows a hidden card.
    /// </summary>
    private static readonly HashSet<string> AdvancedCards = new(StringComparer.OrdinalIgnoreCase)
    {
        "Free shortcuts", "Media keys", "Mute everything", "Automatic ducking", "Streamer mode", "Loudness leveling", "Microphone per app", "Now playing", "Quiet hours",
        "Maximum volume per app", "Remembered routing", "Output device priority", "Competitive mode", "Shortcuts for options", "Backup", "Hidden apps",
    };

    private void SearchClear_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || SearchBox.Text.Length == 0) return;
        SearchBox.Clear();
        e.Handled = true; // the first Esc empties the search; the window only closes on the next one
    }

    private void ApplySearch()
    {
        if (_cards.Count == 0) return; // still being built
        var query = SearchBox.Text;
        var active = SettingsSearch.Normalize(query).Length > 0;
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchClearButton.Visibility = SearchBox.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _searchOpen.Clear();
        var tabHasMatch = new Dictionary<TabItem, bool>();
        var tabHasBasic = new Dictionary<TabItem, bool>(); // a tab with only hidden advanced cards disappears
        var showAdvanced = AdvancedBox.IsChecked == true;
        foreach (var (card, name, tab) in _cards)
        {
            var match = !active || SettingsSearch.Matches(query, CardTexts(card));
            var hiddenAdvanced = !showAdvanced && AdvancedCards.Contains(name) && !active;
            card.Visibility = match && !hiddenAdvanced ? Visibility.Visible : Visibility.Collapsed;
            if (match && active) _searchOpen.Add(name);
            if (tab is not null)
            {
                tabHasMatch[tab] = tabHasMatch.GetValueOrDefault(tab) || match;
                tabHasBasic[tab] = tabHasBasic.GetValueOrDefault(tab) || !hiddenAdvanced;
            }
        }
        foreach (var (tab, has) in tabHasBasic) tab.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        if (Tabs.SelectedItem is TabItem { Visibility: Visibility.Collapsed }) Tabs.SelectedItem = Tabs.Items.OfType<TabItem>().FirstOrDefault(t => t.Visibility == Visibility.Visible);
        foreach (var apply in _applyFolds) apply();
        foreach (var (tab, has) in tabHasMatch)
        {
            if (_noResults.TryGetValue(tab, out var none)) none.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            if (tab.Header is UIElement header) header.Opacity = has ? 1 : 0.4;
        }
    }

    /// <summary>The texts of a card as shown: titles, hints, labels, button and switch texts, tool tips. The "Competitive mode" badges are left out.</summary>
    private IEnumerable<string> CardTexts(DependencyObject d)
    {
        if (d is FrameworkElement fe && _badges.Contains(fe)) yield break;
        if (d is TextBlock { Text.Length: > 0 } tb) yield return tb.Text;
        if (d is HeaderedContentControl { Header: string header }) yield return header;
        if (d is ContentControl { Content: string content }) yield return content;
        if (d is FrameworkElement { ToolTip: string tip }) yield return tip;
        foreach (var child in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            foreach (var text in CardTexts(child)) yield return text;
    }
}
