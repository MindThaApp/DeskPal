using System.Globalization;
using DeskPal.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace DeskPal;

/// <summary>
/// Density-aware, accessible 7-day compliance trends, week-over-week delta, streak trend, and break breakdowns.
/// </summary>
internal sealed class WeeklyTrendsView : UserControl
{
    private const double ChartHeight = 76;

    private readonly MainContext _ctx;
    private readonly Border _card;
    private readonly StackPanel _cardBody;
    private readonly TextBlock _rangeText;
    private readonly StackPanel _emptyPanel;
    private readonly StackPanel _emptyActions;
    private readonly StackPanel _dataPanel;
    private readonly Grid _headerGrid;
    private readonly Grid _kpiGrid;
    private readonly Grid _chartGrid;
    private readonly StackPanel _breakdownPanel;
    private readonly List<Border> _subCards = [];
    private readonly List<ContentControl> _kpiHosts = [];
    private readonly List<Border> _chartBars = [];
    private WeeklyTrends? _last;

    public WeeklyTrendsView(MainContext ctx, bool accentCta = true)
    {
        _ctx = ctx;

        var titleText = new TextBlock { Text = Loc.Get("Trends_Title"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetHeadingLevel(titleText, AutomationHeadingLevel.Level2);
        _rangeText = new TextBlock
        {
            Style = (Style)Application.Current.Resources["SecondaryTextStyle"],
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Typography.SetNumeralAlignment(_rangeText, FontNumeralAlignment.Tabular);
        _headerGrid = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
        _headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _headerGrid.Children.Add(titleText);
        Grid.SetColumn(_rangeText, 1);
        _headerGrid.Children.Add(_rangeText);

        var emptyIcon = new FontIcon { Glyph = "\uE9D2", FontSize = 20, Style = DpStyles.SecondaryIcon };
        AutomationProperties.SetAccessibilityView(emptyIcon, AccessibilityView.Raw);
        var emptyTitle = new TextBlock { Text = Loc.Get("Trends_Title"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        var emptyHeader = new Grid { ColumnSpacing = 8 };
        emptyHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        emptyHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        emptyHeader.Children.Add(emptyIcon);
        Grid.SetColumn(emptyTitle, 1);
        emptyHeader.Children.Add(emptyTitle);
        var emptyText = new TextBlock { Text = Loc.Get("Trends_EmptyText"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Style = DpStyles.Secondary };
        var startStretch = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    DecorativeIcon("\uE768", 13),
                    new TextBlock { Text = Loc.Get("Palette_Stretch"), TextWrapping = TextWrapping.Wrap },
                },
            },
        };
        if (accentCta) startStretch.Style = DpStyles.Primary;
        ToolTipService.SetToolTip(startStretch, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetName(startStretch, Loc.Get("Palette_Stretch"));
        AutomationProperties.SetHelpText(startStretch, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetAutomationId(startStretch, "TrendsEmptyStretchButton");
        startStretch.Click += (_, _) => TickGuard.Run("trends-empty-stretch", () => _ctx.Scheduler.Execute(new TestNudgeCommand()));

        var startEye = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    DecorativeIcon("\uE7B3", 13),
                    new TextBlock { Text = Loc.Get("Home_EyeNow.Content"), TextWrapping = TextWrapping.Wrap },
                },
            },
        };
        ToolTipService.SetToolTip(startEye, Loc.Get("Quick_Tile_Eye_Tip"));
        AutomationProperties.SetName(startEye, Loc.Get("Home_EyeNow.Content"));
        AutomationProperties.SetHelpText(startEye, Loc.Get("Quick_Tile_Eye_Tip"));
        AutomationProperties.SetAutomationId(startEye, "TrendsEmptyEyeButton");
        startEye.Click += (_, _) => TickGuard.Run("trends-empty-eye", () => _ctx.ShowEyeCue());

        var waterTip = Loc.Format("Quick_WaterAdd_Tip", WaterTracking.GlassMl);
        var logWater = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    DecorativeIcon("\uE710", 13),
                    new TextBlock { Text = Loc.Get("Home_WaterAdd.Text"), TextWrapping = TextWrapping.Wrap },
                },
            },
        };
        ToolTipService.SetToolTip(logWater, waterTip);
        AutomationProperties.SetName(logWater, Loc.Get("Home_WaterAdd.Text"));
        AutomationProperties.SetHelpText(logWater, waterTip);
        AutomationProperties.SetAutomationId(logWater, "TrendsEmptyWaterButton");
        logWater.Click += (_, _) => TickGuard.Run("trends-empty-water", () =>
        {
            _ctx.Scheduler.LogWater(WaterTracking.GlassMl);
            _ctx.SaveState();
            Refresh(_ctx.Scheduler.WeeklyTrends());
        });

        _emptyActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { startStretch, startEye, logWater },
        };
        _emptyPanel = new StackPanel
        {
            Spacing = 8,
            Visibility = Visibility.Collapsed,
            Children = { emptyHeader, emptyText, _emptyActions },
        };

        _kpiGrid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        for (var i = 0; i < 3; i++)
        {
            _kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _kpiGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        _chartGrid = new Grid { ColumnSpacing = 6 };
        for (var i = 0; i < 7; i++)
            _chartGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _breakdownPanel = new StackPanel { Spacing = 8 };

        _dataPanel = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                _headerGrid,
                _kpiGrid,
                _chartGrid,
                new TextBlock { Text = Loc.Get("Trends_BreakdownHeader"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Style = DpStyles.Secondary },
                _breakdownPanel,
            },
        };

        _cardBody = new StackPanel { Spacing = 10, Children = { _emptyPanel, _dataPanel } };
        _card = new Border
        {
            BorderThickness = new Thickness(1),
            Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
            Child = _cardBody,
        };
        AutomationProperties.SetName(_card, Loc.Get("Trends_Title"));
        Content = _card;

        Loaded += (_, _) =>
        {
            Appearance.Applied -= OnAppearanceApplied;
            Appearance.Applied += OnAppearanceApplied;
            ApplyDensity();
            UpdateResponsiveLayout();
        };
        Unloaded += (_, _) => Appearance.Applied -= OnAppearanceApplied;
        SizeChanged += (_, _) => UpdateResponsiveLayout();
    }

    public void Refresh(WeeklyTrends trends)
    {
        _last = trends;
        if (!trends.HasData)
        {
            _emptyPanel.Visibility = Visibility.Visible;
            _dataPanel.Visibility = Visibility.Collapsed;
            ApplyDensity();
            return;
        }

        _emptyPanel.Visibility = Visibility.Collapsed;
        _dataPanel.Visibility = Visibility.Visible;

        var culture = CultureInfo.CurrentCulture;
        _rangeText.Text = Loc.Format("Trends_DateRange",
            trends.WindowStart.ToString("MMM d", culture),
            trends.WindowEnd.ToString("MMM d", culture));

        BuildKpis(trends, culture);
        BuildChart(trends, culture);
        BuildBreakdowns(trends);
        ApplyDensity();
    }

    private void BuildKpis(WeeklyTrends trends, CultureInfo culture)
    {
        _kpiGrid.Children.Clear();
        _subCards.Clear();
        _kpiHosts.Clear();

        var deltaText = trends.WeekOverWeekDelta switch
        {
            null => Loc.Get("Trends_DeltaFirstWeek"),
            > 0 => Loc.Format("Trends_DeltaUp", trends.WeekOverWeekDelta.Value),
            < 0 => Loc.Format("Trends_DeltaDown", trends.WeekOverWeekDelta.Value),
            _ => Loc.Get("Trends_DeltaFlat"),
        };
        AddKpi(0,
            Loc.Get("Trends_AverageLabel"),
            Loc.Format("Trends_Percent", trends.AverageScore),
            deltaText,
            Loc.Get("Trends_AverageTip"));

        var bestValue = trends.BestDay is { } best
            ? Loc.Format("Trends_BestDayValue", best.Date.ToString("ddd", culture), best.ComplianceScore)
            : "—";
        var bestSub = trends.BestDay is { } b
            ? b.Date.ToString("MMM d", culture)
            : "";
        AddKpi(1,
            Loc.Get("Trends_BestDayLabel"),
            bestValue,
            bestSub,
            Loc.Get("Trends_BestDayTip"));

        AddKpi(2,
            Loc.Get("Trends_StreakLabel"),
            Loc.Format("Trends_StreakValue", trends.ConsecutiveCompliantDays),
            Loc.Format("Trends_CompliantDays", trends.CompliantDays),
            Loc.Get("Trends_StreakTip"));
    }

    private void AddKpi(int column, string label, string value, string sub, string tip)
    {
        var valText = new TextBlock { Text = value, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Typography.SetNumeralAlignment(valText, FontNumeralAlignment.Tabular);
        var subText = new TextBlock { Text = sub, FontSize = 12, Style = DpStyles.Secondary, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Typography.SetNumeralAlignment(subText, FontNumeralAlignment.Tabular);
        var body = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = label, FontSize = 12, Style = DpStyles.Secondary, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
                valText,
                subText,
            },
        };
        var box = new Border
        {
            Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
            BorderThickness = new Thickness(1),
            Padding = Appearance.CardPadding,
            CornerRadius = Appearance.CardRadius,
            Child = body,
        };
        _subCards.Add(box);

        var host = new ContentControl
        {
            IsTabStop = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = box,
        };
        var accessible = string.IsNullOrEmpty(sub) ? $"{label}: {value}" : $"{label}: {value}. {sub}";
        AutomationProperties.SetName(host, accessible);
        AutomationProperties.SetHelpText(host, tip);
        ToolTipService.SetToolTip(host, tip);
        Grid.SetColumn(host, column);
        _kpiHosts.Add(host);
        _kpiGrid.Children.Add(host);
    }

    private void BuildChart(WeeklyTrends trends, CultureInfo culture)
    {
        _chartGrid.Children.Clear();
        _chartBars.Clear();
        var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var partial = (Brush)Application.Current.Resources["AccentFillColorSecondaryBrush"];
        var track = (Brush)Application.Current.Resources["ControlStrongFillColorDefaultBrush"];

        for (var i = 0; i < trends.Days.Count; i++)
        {
            var day = trends.Days[i];
            var barHeight = !day.HasRecord
                ? 2.0
                : Math.Max(4.0, Math.Round(ChartHeight * (day.ComplianceScore / 100.0)));
            var barBrush = !day.HasRecord
                ? track
                : day.GoalMet ? accent : day.ComplianceScore > 0 ? partial : track;

            var pctLabel = new TextBlock
            {
                Text = day.HasRecord ? Loc.Format("Trends_Percent", day.ComplianceScore) : "—",
                FontSize = 12,
                Opacity = day.HasRecord ? 0.9 : 0.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsTextSelectionEnabled = true,
            };
            Typography.SetNumeralAlignment(pctLabel, FontNumeralAlignment.Tabular);

            var bar = new Border
            {
                Height = barHeight,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(6, 0, 6, 0),
                CornerRadius = new CornerRadius(3),
                Background = barBrush,
                Opacity = day.HasRecord ? 1.0 : 0.35,
            };
            _chartBars.Add(bar);

            var trackBox = new Grid
            {
                Height = ChartHeight,
                VerticalAlignment = VerticalAlignment.Bottom,
                Children = { bar },
            };

            var dayLabel = new TextBlock
            {
                Text = day.Date.ToString("ddd", culture),
                FontSize = 12,
                Opacity = day.Date == trends.WindowEnd ? 1.0 : 0.75,
                FontWeight = day.Date == trends.WindowEnd ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsTextSelectionEnabled = true,
            };

            var column = new StackPanel
            {
                Spacing = 4,
                Children = { pctLabel, trackBox, dayLabel },
            };

            var dateText = day.Date.ToString("dddd, MMM d", culture);
            var summary = day.HasRecord
                ? Loc.Format("Trends_DayBarAccessible", dateText, day.ComplianceScore, day.Stretches, day.EyeBreaks, day.Walks, day.WaterMl)
                : Loc.Format("Trends_DayBarEmptyAccessible", dateText);
            if (day.HasRecord && day.Relaxed)
                summary += " (" + Loc.Get("Trends_DayBarRelaxedNote") + ")";

            var host = new ContentControl
            {
                IsTabStop = false,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = column,
            };
            AutomationProperties.SetName(host, summary);
            AutomationProperties.SetHelpText(host, summary);
            ToolTipService.SetToolTip(host, summary);
            Grid.SetColumn(host, i);
            _chartGrid.Children.Add(host);
        }
    }

    private void BuildBreakdowns(WeeklyTrends trends)
    {
        _breakdownPanel.Children.Clear();
        AddBreakdown(Loc.Get("Trends_Breakdown_Posture"), Loc.Get("Trends_Breakdown_PostureTip"), trends.Posture, water: false);
        AddBreakdown(Loc.Get("Trends_Breakdown_Eyes"), Loc.Get("Trends_Breakdown_EyesTip"), trends.Eyes, water: false);
        AddBreakdown(Loc.Get("Trends_Breakdown_Walks"), Loc.Get("Trends_Breakdown_WalksTip"), trends.Walks, water: false);
        AddBreakdown(Loc.Get("Trends_Breakdown_Hydration"), Loc.Get("Trends_Breakdown_HydrationTip"), trends.Hydration, water: true);
    }

    private void AddBreakdown(string label, string tip, TrendBreakdown item, bool water)
    {
        string valueText;
        if (water)
        {
            valueText = item.Goal > 0
                ? Loc.Format("Trends_BreakdownWater", item.Done, item.Goal)
                : Loc.Format("Trends_BreakdownWaterNoGoal", item.Done);
        }
        else
        {
            valueText = item.Goal > 0
                ? Loc.Format("Trends_BreakdownItem", item.Done, item.Goal)
                : item.Done.ToString(CultureInfo.CurrentCulture);
        }

        var pctText = item.Goal > 0 ? $" ({Loc.Format("Trends_Percent", item.CompliancePercent)})" : "";

        var rowHeader = new Grid { ColumnSpacing = 8 };
        rowHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rowHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rowHeader.Children.Add(new TextBlock { Text = label, FontSize = 13, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        var right = new TextBlock { Text = valueText + pctText, FontSize = 12, Style = DpStyles.Secondary, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        Typography.SetNumeralAlignment(right, FontNumeralAlignment.Tabular);
        Grid.SetColumn(right, 1);
        rowHeader.Children.Add(right);

        var bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = item.Goal > 0 ? item.CompliancePercent : 0,
            IsIndeterminate = false,
        };
        var accessible = $"{label}: {valueText}{pctText}";
        AutomationProperties.SetName(bar, accessible);
        AutomationProperties.SetHelpText(bar, tip);
        ToolTipService.SetToolTip(bar, tip);

        var container = new StackPanel { Spacing = 4, Children = { rowHeader, bar } };
        ToolTipService.SetToolTip(container, tip);
        _breakdownPanel.Children.Add(container);
    }

    private static FontIcon DecorativeIcon(string glyph, double size)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = size };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    private void OnAppearanceApplied() => TickGuard.Run("trends-appearance", () =>
    {
        if (_last is not null) Refresh(_last);
        else ApplyDensity();
    });

    private void ApplyDensity()
    {
        var padding = Appearance.CardPadding;
        var radius = Appearance.CardRadius;
        var spacing = Appearance.RowSpacing;

        _card.Padding = padding;
        _card.CornerRadius = radius;
        _cardBody.Spacing = spacing + 2;
        _dataPanel.Spacing = spacing + 4;
        _kpiGrid.ColumnSpacing = spacing;
        _kpiGrid.RowSpacing = spacing;
        _breakdownPanel.Spacing = spacing;
        foreach (var sub in _subCards)
        {
            sub.Padding = padding;
            sub.CornerRadius = radius;
        }
        if (_last is { HasData: true })
            _chartGrid.ColumnSpacing = ActualWidth > 0 && ActualWidth < 360 ? 2 : Math.Max(4, spacing - 2);
        UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        var width = ActualWidth;
        if (width <= 0) return;

        var stackHeader = width < 340;
        _headerGrid.ColumnDefinitions[1].Width = stackHeader ? new GridLength(0) : GridLength.Auto;
        Grid.SetColumn(_rangeText, stackHeader ? 0 : 1);
        Grid.SetRow(_rangeText, stackHeader ? 1 : 0);

        var stackKpis = width < 460;
        _kpiGrid.ColumnDefinitions[1].Width = stackKpis ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        _kpiGrid.ColumnDefinitions[2].Width = stackKpis ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        for (var i = 0; i < _kpiHosts.Count; i++)
        {
            Grid.SetColumn(_kpiHosts[i], stackKpis ? 0 : i);
            Grid.SetRow(_kpiHosts[i], stackKpis ? i : 0);
        }

        var narrowChart = width < 360;
        _chartGrid.ColumnSpacing = narrowChart ? 2 : Math.Max(4, Appearance.RowSpacing - 2);
        var margin = narrowChart ? new Thickness(2, 0, 2, 0) : new Thickness(6, 0, 6, 0);
        foreach (var bar in _chartBars) bar.Margin = margin;
        _emptyActions.Orientation = width < 480 ? Orientation.Vertical : Orientation.Horizontal;
    }
}
