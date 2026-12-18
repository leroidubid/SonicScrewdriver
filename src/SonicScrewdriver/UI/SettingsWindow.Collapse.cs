using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SonicScrewdriver.UI;

// Foldable cards: the title of each card becomes a clickable header with a chevron, and the rest of the card is
// wrapped in a body panel that is hidden when the card is folded. Built in code after BuildCompetitiveMarks, so
// the "Competitive mode" badge and the greying keep working (the body only moves the card's own children).
public partial class SettingsWindow
{
    private readonly HashSet<string> _collapsed = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _cardOrder = new();

    /// <summary>Titles of the folded cards, in the order of the window.</summary>
    public List<string> CollapsedCards => _cardOrder.Where(_collapsed.Contains).ToList();

    private void InitCollapse(IEnumerable<string>? collapsed)
    {
        foreach (var title in collapsed ?? Array.Empty<string>()) _collapsed.Add(title);
        var cardStyle = (Style)FindResource("Card");
        var titleStyle = (Style)FindResource("CardTitle");
        foreach (var card in LogicalDescendants(this).OfType<Border>().Where(b => b.Style == cardStyle).ToList())
        {
            // The card's content is a StackPanel, alone or (with a competitive badge) the first child of a Grid.
            var content = card.Child is Grid grid ? grid.Children.OfType<StackPanel>().FirstOrDefault() : card.Child as StackPanel;
            if (content is null || content.Children.Count < 2 || content.Children[0] is not TextBlock { Style: var s } title || !ReferenceEquals(s, titleStyle)) continue;
            var name = title.Text;
            if (!_cardOrder.Contains(name)) _cardOrder.Add(name);

            var body = new StackPanel();
            while (content.Children.Count > 1)
            {
                var child = content.Children[1];
                content.Children.RemoveAt(1);
                body.Children.Add(child);
            }
            content.Children.RemoveAt(0);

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
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(chevron);
            header.Children.Add(title);
            var click = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Child = header, ToolTip = "Click to fold or unfold" };
            content.Children.Add(click);
            content.Children.Add(body);

            void Apply()
            {
                var folded = _collapsed.Contains(name);
                body.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
                ((RotateTransform)chevron.RenderTransform).Angle = folded ? -90 : 0;
            }
            click.MouseLeftButtonUp += (_, e) =>
            {
                if (!_collapsed.Remove(name)) _collapsed.Add(name);
                Apply();
                e.Handled = true;
            };
            Apply();
        }
    }
}
