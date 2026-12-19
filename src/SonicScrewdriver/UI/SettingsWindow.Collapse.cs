using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.UI;

// Foldable cards: the title of each card becomes a clickable header with a chevron, and the rest of the card is
// wrapped in a body panel that is hidden when the card is folded. Built in code after BuildCompetitiveMarks, so
// the "Competitive mode" badge and the greying keep working (the body only moves the card's own children).
public partial class SettingsWindow
{
    private readonly HashSet<string> _collapsed = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _cardOrder = new();
    private readonly List<Action> _applyFolds = new();

    /// <summary>Folds or unfolds every card of the window (the state is saved like any other fold).</summary>
    private void SetAllFolded(bool folded)
    {
        if (folded) foreach (var name in _cardOrder) _collapsed.Add(name);
        else _collapsed.Clear();
        foreach (var apply in _applyFolds) apply();
    }

    private void ExpandAll_Click(object sender, RoutedEventArgs e) => SetAllFolded(false);
    private void CollapseAll_Click(object sender, RoutedEventArgs e) => SetAllFolded(true);

    /// <summary>Titles of the folded cards, in the order of the window.</summary>
    public List<string> CollapsedCards => _cardOrder.Where(_collapsed.Contains).ToList();

    /// <summary>Null (never configured): every card starts folded. A list, even empty, is the saved state.</summary>
    private void InitCollapse(IEnumerable<string>? collapsed)
    {
        var foldAll = collapsed is null;
        foreach (var title in collapsed ?? Array.Empty<string>()) _collapsed.Add(title);
        var switchStyle = (Style)FindResource("SwitchToggle");
        var cardStyle = (Style)FindResource("Card");
        var titleStyle = (Style)FindResource("CardTitle");
        foreach (var card in LogicalDescendants(this).OfType<Border>().Where(b => b.Style == cardStyle).ToList())
        {
            // The card's content is a StackPanel, alone or (with a competitive badge) the first child of a Grid.
            var content = card.Child is Grid grid ? grid.Children.OfType<StackPanel>().FirstOrDefault() : card.Child as StackPanel;
            if (content is null || content.Children.Count < 2 || content.Children[0] is not TextBlock { Style: var s } title || !ReferenceEquals(s, titleStyle)) continue;
            var name = title.Text;
            if (!_cardOrder.Contains(name)) _cardOrder.Add(name);
            if (foldAll) _collapsed.Add(name);
            RegisterCard(card, name);

            var body = new StackPanel();
            while (content.Children.Count > 1)
            {
                var child = content.Children[1];
                content.Children.RemoveAt(1);
                body.Children.Add(child);
            }
            content.Children.RemoveAt(0);

            // A card greyed out in competitive mode is disabled as a whole; its title must stay clickable to fold or unfold it,
            // so only the body is disabled (the header switch still follows the greyed state through its binding).
            if (_dimmed is not null && _dimmed.IndexOf(content) is var at and >= 0)
            {
                var on = content.IsEnabled;
                _dimmed[at] = body;
                content.IsEnabled = true;
                content.Opacity = 1;
                body.IsEnabled = on;
                body.Opacity = on ? 1 : 0.4;
            }

            var chevron = new TextBlock
            {
                Text = "\uE70D", // Segoe MDL2 Assets: ChevronDown
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 12,
                Foreground = (Brush)FindResource("SubtleBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 8, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(),
            };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(chevron);
            titleRow.Children.Add(title);
            var click = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Child = titleRow, ToolTip = Loc.T("Click to fold or unfold") };
            var header = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            header.Children.Add(click);
            if (HeaderSwitch(body, switchStyle) is { } headerSwitch) header.Children.Add(headerSwitch);
            content.Children.Add(header);
            content.Children.Add(body);

            void Apply()
            {
                var folded = _collapsed.Contains(name) && !_searchOpen.Contains(name); // a search match shows unfolded, whatever is saved
                body.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
                ((RotateTransform)chevron.RenderTransform).Angle = folded ? -90 : 0;
            }
            click.MouseLeftButtonUp += (_, e) =>
            {
                if (_searchOpen.Contains(name)) { e.Handled = true; return; } // shown unfolded by the search: nothing to fold
                if (!_collapsed.Remove(name)) _collapsed.Add(name);
                Apply();
                e.Handled = true;
            };
            _applyFolds.Add(Apply);
            Apply();
        }
    }

    /// <summary>
    /// The card's main on/off switch (the first switch of its body, unless a shortcut box comes first) shown in the header,
    /// so it can be set while the card is folded. The original stays in the card, hidden: the code and the bindings keep using it,
    /// and the header switch mirrors its state, its enabled state and its greying.
    /// </summary>
    private CheckBox? HeaderSwitch(StackPanel body, Style switchStyle)
    {
        CheckBox? original = null;
        foreach (var d in LogicalDescendants(body))
        {
            if (d is KeyCaptureBox) return null;
            if (d is CheckBox c && ReferenceEquals(c.Style, switchStyle)) { original = c; break; }
        }
        if (original is null) return null;
        var proxy = new CheckBox
        {
            Style = switchStyle,
            Margin = new Thickness(18, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)FindResource("SubtleBrush"),
            ToolTip = original.Content as string,
        };
        proxy.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
            new System.Windows.Data.Binding(nameof(CheckBox.IsChecked)) { Source = original, Mode = System.Windows.Data.BindingMode.TwoWay });
        proxy.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding(nameof(IsEnabled)) { Source = original });
        proxy.SetBinding(OpacityProperty, new System.Windows.Data.Binding(nameof(Opacity)) { Source = original });
        void State() => proxy.Content = proxy.IsChecked == true ? Loc.T("On") : Loc.T("Off");
        proxy.Checked += (_, _) => State();
        proxy.Unchecked += (_, _) => State();
        State();
        original.Visibility = Visibility.Collapsed;
        return proxy;
    }
}
