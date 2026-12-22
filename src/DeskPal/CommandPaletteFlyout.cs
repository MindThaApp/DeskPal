using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Windows.Foundation;
using Windows.System;

namespace DeskPal;

// Ctrl+K light-dismiss flyout in the main window: a search box over a filtered list of commands.
// Enter runs the selected row, Up/Down move, Esc or clicking outside dismisses cleanly without a modal dialog.
internal static class CommandPaletteFlyout
{
    private static Flyout? _activeFlyout;

    public static void Show(FrameworkElement host, MainContext ctx, FrameworkElement? anchor = null)
    {
        if (_activeFlyout is { } open)
        {
            open.Hide();
            return;
        }
        if (host.XamlRoot is not { } root) return;

        try
        {
            var all = Commands(ctx);
            PaletteCommand? chosen = null;

            var box = new TextBox { PlaceholderText = Loc.Get("Palette_Search"), FontSize = 14 };
            ToolTipService.SetToolTip(box, Loc.Get("Shell_Palette_Tip"));
            AutomationProperties.SetName(box, Loc.Get("Palette_SearchName"));
            AutomationProperties.SetHelpText(box, Loc.Get("Shell_Palette_Tip"));
            AutomationProperties.SetAutomationId(box, "CommandPaletteSearchBox");

            var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 280, IsItemClickEnabled = true };
            ToolTipService.SetToolTip(list, Loc.Get("Palette_ListName"));
            AutomationProperties.SetName(list, Loc.Get("Palette_ListName"));
            AutomationProperties.SetHelpText(list, Loc.Get("Palette_ListName"));

            var empty = new TextBlock { Text = Loc.Get("Palette_Empty"), FontSize = 14, TextWrapping = TextWrapping.Wrap, Style = DpStyles.Secondary, IsTextSelectionEnabled = true };
            var clear = new Button { Content = Loc.Get("Common_ClearSearch"), HorizontalAlignment = HorizontalAlignment.Left };
            ToolTipService.SetToolTip(clear, Loc.Get("Common_ClearSearch_Tip"));
            AutomationProperties.SetName(clear, Loc.Get("Common_ClearSearch"));
            AutomationProperties.SetHelpText(clear, Loc.Get("Common_ClearSearch_Tip"));
            AutomationProperties.SetAutomationId(clear, "CommandPaletteClearButton");
            var emptyPanel = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed, Margin = new Thickness(4, 8, 4, 0), Children = { empty, clear } };
            clear.Click += (_, _) => TickGuard.Run("palette-clear", () =>
            {
                box.Text = "";
                box.Focus(FocusState.Programmatic);
            });

            var width = Math.Min(400, Math.Max(220, root.Size.Width - 64));
            var panel = new StackPanel
            {
                Spacing = 8,
                Width = width,
                FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                Children = { box, list, emptyPanel },
            };
            AutomationProperties.SetAutomationId(panel, "CommandPalettePanel");

            var presenterStyle = new Style(typeof(FlyoutPresenter));
            presenterStyle.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, width + 24));
            presenterStyle.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, width + 32));
            presenterStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12)));

            var flyout = new Flyout
            {
                ShouldConstrainToRootBounds = true,
                LightDismissOverlayMode = LightDismissOverlayMode.Off,
                FlyoutPresenterStyle = presenterStyle,
                Content = panel,
            };

            void Fill()
            {
                var shown = CommandPalette.Filter(all, box.Text);
                list.Items.Clear();
                foreach (var c in shown)
                {
                    var row = new Grid { ColumnSpacing = 12 };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.Children.Add(new TextBlock { Text = c.Title, FontSize = 14, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                    if (!string.IsNullOrEmpty(c.Shortcut))
                    {
                        var key = new TextBlock
                        {
                            Text = c.Shortcut,
                            FontSize = 12,
                            Style = (Style)Application.Current.Resources["SecondaryTextStyle"],
                            VerticalAlignment = VerticalAlignment.Center,
                        };
                        Typography.SetNumeralAlignment(key, FontNumeralAlignment.Tabular);
                        Grid.SetColumn(key, 1);
                        row.Children.Add(key);
                    }
                    var item = new ListViewItem { Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch, Tag = c };
                    var itemHelp = string.IsNullOrEmpty(c.Shortcut) ? c.Title : $"{c.Title} ({c.Shortcut})";
                    AutomationProperties.SetName(item, c.Title);
                    AutomationProperties.SetHelpText(item, itemHelp);
                    ToolTipService.SetToolTip(item, itemHelp);
                    if (!string.IsNullOrEmpty(c.Shortcut)) AutomationProperties.SetAcceleratorKey(item, c.Shortcut);
                    list.Items.Add(item);
                }
                Appearance.ScaleFlyout(panel);
                if (list.Items.Count > 0) list.SelectedIndex = 0;
                emptyPanel.Visibility = CommandPalette.IsEmptySearch(shown.Count, box.Text) ? Visibility.Visible : Visibility.Collapsed;
            }

            void Pick(object? row)
            {
                if (row is ListViewItem { Tag: PaletteCommand c })
                {
                    chosen = c;
                    flyout.Hide();
                }
            }

            void Move(int delta)
            {
                if (list.Items.Count == 0) return;
                list.SelectedIndex = Math.Clamp(list.SelectedIndex + delta, 0, list.Items.Count - 1);
                list.ScrollIntoView(list.SelectedItem);
            }

            box.TextChanged += (_, _) => Fill();
            box.KeyDown += (_, e) =>
            {
                switch (e.Key)
                {
                    case VirtualKey.Down: e.Handled = true; Move(1); break;
                    case VirtualKey.Up: e.Handled = true; Move(-1); break;
                    case VirtualKey.Enter: e.Handled = true; TickGuard.Run("palette-run", () => Pick(list.SelectedItem)); break;
                    case VirtualKey.Escape: e.Handled = true; flyout.Hide(); break;
                }
            };
            list.KeyDown += (_, e) =>
            {
                if (e.Key == VirtualKey.Escape)
                {
                    e.Handled = true;
                    flyout.Hide();
                }
            };
            list.ItemClick += (_, e) => TickGuard.Run("palette-click", () => Pick(e.ClickedItem));
            flyout.Opened += (_, _) =>
            {
                Appearance.ScaleFlyout(panel);
                box.Focus(FocusState.Keyboard);
                Motion.Fade(panel, 0, 1, 150, isOpen: true);
            };
            flyout.Closed += (_, _) =>
            {
                if (ReferenceEquals(_activeFlyout, flyout)) _activeFlyout = null;
                if (chosen is { } selected) TickGuard.Run("palette-command", () => Run(selected.Id, ctx));
            };

            Fill();
            _activeFlyout = flyout;

            if (anchor is Button { IsLoaded: true, Visibility: Visibility.Visible } && anchor.ActualWidth > 0)
            {
                flyout.ShowAt(anchor, new FlyoutShowOptions
                {
                    Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft,
                    ShowMode = FlyoutShowMode.Standard,
                });
            }
            else
            {
                var target = root.Content as FrameworkElement ?? host;
                var targetWidth = target.ActualWidth > 0 ? target.ActualWidth : root.Size.Width;
                flyout.ShowAt(target, new FlyoutShowOptions
                {
                    Placement = FlyoutPlacementMode.Bottom,
                    Position = new Point(Math.Max(160, targetWidth / 2.0), 8),
                    ShowMode = FlyoutShowMode.Standard,
                });
            }
        }
        catch (Exception ex)
        {
            _activeFlyout = null;
            Logger.Log("palette failed: " + ex.Message);
        }
    }

    private static List<PaletteCommand> Commands(MainContext ctx)
    {
        PaletteCommand Go(string tag, string nameKey, string keywords = "", string shortcut = "") =>
            new("go:" + tag, Loc.Format("Palette_GoTo", Loc.Get(nameKey)), keywords, shortcut);
        PaletteCommand GoSection(string sectionKey, string keywords = "") =>
            Go("settings#" + Loc.Get(sectionKey), sectionKey, keywords);
        return
        [
            Go("home", "Main_Nav_Home", "bloop mascot overview", "Ctrl+1"),
            Go("today", "Main_Nav_Today", "stats history streaks", "Ctrl+2"),
            new("weeklyTrends", Loc.Get("Palette_WeeklyTrends"), "chart compliance"),
            Go("bloop", "Main_Nav_Bloop", "customise customize style look avatar hat pot", "Ctrl+3"),
            Go("garden", "Main_Nav_Garden", "sprout plant growth", "Ctrl+4"),
            Go("pro", "Main_Nav_Pro", "pro evolution licence license trial", "Ctrl+5"),
            Go("about", "Main_Nav_About", "version privacy data folder", "Ctrl+6"),
            Go("settings", "Settings_Title", "open settings preferences options", "Ctrl+,"),
            GoSection("Settings_Section_Reminders", "stretch eyes water walk sit stand"),
            GoSection("Settings_Section_WorkingHours", "schedule days start end"),
            GoSection("Settings_Section_Appearance", "theme dark light accent material corners density text motion"),
            GoSection("Settings_Section_Language", "locale translation"),
            GoSection("Settings_Section_Portal", "automation portal control"),
            GoSection("Settings_Section_Privacy", "crash reports"),
            GoSection("Settings_Section_Backup", "export import json"),
            new("stretch", Loc.Get("Palette_Stretch"), "exercise break"),
            new("eye", Loc.Get("Palette_Eye"), "20-20-20 rest"),
            new("pause", Loc.Get(ctx.Scheduler.ManualHold is null ? "Common_Pause30" : "Common_Resume"), "hold"),
            new("water", Loc.Get("Palette_Water"), "hydration glass"),
            new("pause1h", Loc.Get("Palette_Pause1h"), "hold"),
            new("pauseTomorrow", Loc.Get("Palette_PauseTomorrow"), "hold"),
            new("sounds", Loc.Get(ctx.Hub.InteractionSounds ? "Home_SoundsOff" : "Home_SoundsOn"), "audio mute"),
            new("tour", Loc.Get("Tour_Open"), "guide help"),
            new("whatsNew", Loc.Get("About_WhatsNew"), "changelog release"),
            new("feedback", Loc.Get("SendFeedback"), "bug idea"),
        ];
    }

    private static void Run(string id, MainContext ctx)
    {
        switch (id)
        {
            case "stretch": ctx.Scheduler.Execute(new TestNudgeCommand()); break;
            case "eye": ctx.ShowEyeCue(); break;
            case "pause": ctx.Scheduler.Execute(ctx.Scheduler.ManualHold is null ? new PauseCommand(Minutes: 30) : new ResumeCommand()); break;
            case "water": ctx.Scheduler.LogWater(WaterTracking.GlassMl); ctx.SaveState(); break;
            case "pause1h": ctx.Scheduler.Execute(new PauseCommand(Minutes: 60)); break;
            case "pauseTomorrow": ctx.Scheduler.Execute(new PauseCommand(UntilTomorrow: true)); break;
            case "sounds": ctx.Hub.InteractionSounds = !ctx.Hub.InteractionSounds; break;
            case "tour": TourWindow.Open(); break;
            case "whatsNew": WhatsNewWindow.Open(ctx.Navigate); break;
            case "feedback": FeedbackLink.Open(); break;
            case "weeklyTrends": ctx.Navigate("today"); break;
            case "settings": ctx.Navigate("settings"); break;
            default: if (id.StartsWith("go:")) ctx.Navigate(id[3..]); break;
        }
    }
}
