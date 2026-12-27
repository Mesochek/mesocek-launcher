using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SampLauncher.Controls;

public sealed record SettingHoverInfo(string Title, string Description, string FpsImpact, string FpsTag, string ImpactKind);

public static class SettingMeta
{
    public static event Action<SettingHoverInfo?>? HoveredChanged;

    public static readonly DependencyProperty TitleProperty = DependencyProperty.RegisterAttached(
        "Title", typeof(string), typeof(SettingMeta), new PropertyMetadata("", OnMetaChanged));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.RegisterAttached(
        "Description", typeof(string), typeof(SettingMeta), new PropertyMetadata("", OnMetaChanged));

    public static readonly DependencyProperty FpsImpactProperty = DependencyProperty.RegisterAttached(
        "FpsImpact", typeof(string), typeof(SettingMeta), new PropertyMetadata("", OnMetaChanged));

    public static readonly DependencyProperty FpsTagProperty = DependencyProperty.RegisterAttached(
        "FpsTag", typeof(string), typeof(SettingMeta), new PropertyMetadata("", OnMetaChanged));

    public static readonly DependencyProperty ImpactKindProperty = DependencyProperty.RegisterAttached(
        "ImpactKind", typeof(string), typeof(SettingMeta), new PropertyMetadata("Neutral", OnMetaChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(SettingMeta), new PropertyMetadata(false));

    public static string GetTitle(DependencyObject obj) => (string)obj.GetValue(TitleProperty);
    public static void SetTitle(DependencyObject obj, string value) => obj.SetValue(TitleProperty, value);

    public static string GetDescription(DependencyObject obj) => (string)obj.GetValue(DescriptionProperty);
    public static void SetDescription(DependencyObject obj, string value) => obj.SetValue(DescriptionProperty, value);

    public static string GetFpsImpact(DependencyObject obj) => (string)obj.GetValue(FpsImpactProperty);
    public static void SetFpsImpact(DependencyObject obj, string value) => obj.SetValue(FpsImpactProperty, value);

    public static string GetFpsTag(DependencyObject obj) => (string)obj.GetValue(FpsTagProperty);
    public static void SetFpsTag(DependencyObject obj, string value) => obj.SetValue(FpsTagProperty, value);

    public static string GetImpactKind(DependencyObject obj) => (string)obj.GetValue(ImpactKindProperty);
    public static void SetImpactKind(DependencyObject obj, string value) => obj.SetValue(ImpactKindProperty, value);

    private static void OnMetaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;
        if ((bool)fe.GetValue(HookedProperty)) return;
        fe.SetValue(HookedProperty, true);

        ToolTipService.SetInitialShowDelay(fe, 140);
        ToolTipService.SetBetweenShowDelay(fe, 40);
        ToolTipService.SetShowDuration(fe, 30000);

        fe.MouseEnter += OnElementMouseEnter;
    }

    private static void OnElementMouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement fe) return;
        var info = ExtractInfo(fe);
        if (string.IsNullOrWhiteSpace(info.Title)) return;

        fe.ToolTip ??= BuildRichToolTip(info);

        // Prefer the innermost element carrying SettingMeta under the cursor so parent containers never override child cards.
        DependencyObject? cur = Mouse.DirectlyOver as DependencyObject;
        while (cur != null)
        {
            if (cur is FrameworkElement target && !string.IsNullOrWhiteSpace(GetTitle(target)))
            {
                HoveredChanged?.Invoke(ExtractInfo(target));
                return;
            }
            cur = VisualTreeHelper.GetParent(cur) ?? LogicalTreeHelper.GetParent(cur);
        }

        HoveredChanged?.Invoke(info);
    }

    public static SettingHoverInfo ExtractInfo(DependencyObject d) => new(
        GetTitle(d),
        GetDescription(d),
        GetFpsImpact(d),
        GetFpsTag(d),
        GetImpactKind(d));

    public static (Color Bg, Color Border, Color HeaderFg) ResolveImpactColors(string kind) => kind switch
    {
        "Boost" => (Color.FromRgb(21, 128, 61), Color.FromRgb(34, 197, 94), Color.FromRgb(22, 163, 74)),
        "Heavy" => (Color.FromRgb(190, 18, 60), Color.FromRgb(244, 63, 94), Color.FromRgb(225, 29, 72)),
        "Medium" => (Color.FromRgb(180, 83, 9), Color.FromRgb(245, 158, 11), Color.FromRgb(217, 119, 6)),
        "Light" => (Color.FromRgb(3, 105, 161), Color.FromRgb(14, 165, 233), Color.FromRgb(2, 132, 199)),
        _ => (Color.FromRgb(51, 65, 85), Color.FromRgb(148, 163, 184), Color.FromRgb(100, 116, 139))
    };

    private static ToolTip BuildRichToolTip(SettingHoverInfo info)
    {
        var (bg, brd, hfg) = ResolveImpactColors(info.ImpactKind);
        var root = new StackPanel { MaxWidth = 340 };

        var headGrid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        headGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tbTitle = new TextBlock
        {
            Text = info.Title,
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        tbTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        headGrid.Children.Add(tbTitle);

        if (!string.IsNullOrWhiteSpace(info.FpsTag))
        {
            var pill = new Border
            {
                Background = new SolidColorBrush(bg),
                BorderBrush = new SolidColorBrush(brd),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = info.FpsTag,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                }
            };
            Grid.SetColumn(pill, 1);
            headGrid.Children.Add(pill);
        }
        root.Children.Add(headGrid);

        if (!string.IsNullOrWhiteSpace(info.Description))
        {
            var lblWhat = new TextBlock
            {
                Text = "ЧТО ДЕЛАЕТ",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 2)
            };
            lblWhat.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            root.Children.Add(lblWhat);

            var tbDesc = new TextBlock
            {
                Text = info.Description,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17,
                Margin = new Thickness(0, 0, 0, 8)
            };
            tbDesc.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            root.Children.Add(tbDesc);
        }

        if (!string.IsNullOrWhiteSpace(info.FpsImpact))
        {
            var fpsBox = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 7, 9, 7),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(40, brd.R, brd.G, brd.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(145, brd.R, brd.G, brd.B))
            };
            var fpsStack = new StackPanel();
            var fpsHeader = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            fpsHeader.Children.Add(new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = new SolidColorBrush(brd),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0)
            });
            fpsHeader.Children.Add(new TextBlock
            {
                Text = "ВЛИЯНИЕ НА FPS",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(hfg)
            });
            fpsStack.Children.Add(fpsHeader);

            var tbFps = new TextBlock
            {
                Text = info.FpsImpact,
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 16.5
            };
            tbFps.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            fpsStack.Children.Add(tbFps);

            fpsBox.Child = fpsStack;
            root.Children.Add(fpsBox);
        }

        return new ToolTip { Content = root };
    }
}
