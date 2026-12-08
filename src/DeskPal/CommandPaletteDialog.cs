using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Windows.System;

namespace DeskPal;

// Ctrl+K overlay in the main window: a search box over a filtered list of commands. Enter runs the selected row,
// Up and Down move, Esc closes (ContentDialog's own behaviour). It reuses the Home buttons' handlers and the nav pages.
internal static class CommandPaletteDialog
{
    private static bool _open;

    public static async void Show(XamlRoot root, MainContext ctx)
    {
        if (_open) return;
        _open = true;
        try
        {
            var all = Commands(ctx);
            PaletteCommand? chosen = null;
            var box = new TextBox { PlaceholderText = Loc.Get("Palette_Search"), FontSize = 14 };
            AutomationProperties.SetName(box, Loc.Get("Palette_SearchName"));
            AutomationProperties.SetAutomationId(box, "CommandPaletteSearchBox");
            var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 280, IsItemClickEnabled = true };
            AutomationProperties.SetName(list, Loc.Get("Palette_ListName"));
            var empty = new TextBlock { Text = Loc.Get("Palette_Empty"), FontSize = 14, TextWrapping = TextWrapping.Wrap, Opacity = 0.7 };
            var clear = new Button { Content = Loc.Get("Common_ClearSearch"), HorizontalAlignment = HorizontalAlignment.Left };
            ToolTipService.SetToolTip(clear, Loc.Get("Common_ClearSearch_Tip"));
            AutomationProperties.SetName(clear, Loc.Get("Common_ClearSearch"));
            AutomationProperties.SetHelpText(clear, Loc.Get("Common_ClearSearch_Tip"));
            var emptyPanel = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed, Margin = new Thickness(4, 8, 4, 0), Children = { empty, clear } };
            clear.Click += (_, _) => TickGuard.Run("palette-clear", () =>
            {
                box.Text = "";
                box.Focus(FocusState.Programmatic);
            });
            var minW = Math.Min(380, Math.Max(220, root.Size.Width - 64));
            var panel = new StackPanel { Spacing = 8, MinWidth = minW, Children = { box, list, emptyPanel } };
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                Content = panel,
                DefaultButton = ContentDialogButton.None,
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
                    AutomationProperties.SetName(item, c.Title);
                    if (!string.IsNullOrEmpty(c.Shortcut)) AutomationProperties.SetAcceleratorKey(item, c.Shortcut);
                    list.Items.Add(item);
                }
                if (list.Items.Count > 0) list.SelectedIndex = 0;
                emptyPanel.Visibility = CommandPalette.IsEmptySearch(shown.Count, box.Text) ? Visibility.Visible : Visibility.Collapsed;
            }
            void Pick(object? row)
            {
                if (row is ListViewItem { Tag: PaletteCommand c }) { chosen = c; dialog.Hide(); }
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
                }
            };
            list.ItemClick += (_, e) => TickGuard.Run("palette-click", () => Pick(e.ClickedItem));
            dialog.Opened += (_, _) =>
            {
                box.Focus(FocusState.Keyboard);
                Motion.Fade(panel, 0, 1, 150, isOpen: true);
            };
            Fill();
            await dialog.ShowAsync();
            if (chosen is not null) TickGuard.Run("palette-command", () => Run(chosen.Id, ctx));
        }
        catch (Exception ex) { Logger.Log("palette failed: " + ex.Message); }
        finally { _open = false; }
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
