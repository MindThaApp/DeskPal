using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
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
            var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 280, IsItemClickEnabled = true };
            AutomationProperties.SetName(list, Loc.Get("Palette_ListName"));
            var empty = new TextBlock { Text = Loc.Get("Palette_Empty"), FontSize = 14, Opacity = 0.7 };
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
            var panel = new StackPanel { Spacing = 8, MinWidth = 380, Children = { box, list, emptyPanel } };
            var dialog = new ContentDialog { XamlRoot = root, Content = panel, DefaultButton = ContentDialogButton.None };

            void Fill()
            {
                var shown = CommandPalette.Filter(all, box.Text);
                list.Items.Clear();
                foreach (var c in shown)
                {
                    var item = new ListViewItem { Content = new TextBlock { Text = c.Title, FontSize = 14 }, Tag = c };
                    AutomationProperties.SetName(item, c.Title);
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
                if (!Motion.Enabled) return;
                panel.Opacity = 0;
                var fade = new DoubleAnimation { From = 0, To = 1, Duration = Motion.Ms(150), EnableDependentAnimation = true };
                Storyboard.SetTarget(fade, panel);
                Storyboard.SetTargetProperty(fade, "Opacity");
                var sb = new Storyboard();
                sb.Children.Add(fade);
                sb.Begin();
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
        PaletteCommand Go(string tag, string nameKey) => new("go:" + tag, Loc.Format("Palette_GoTo", Loc.Get(nameKey)));
        return
        [
            Go("home", "Main_Nav_Home"),
            Go("today", "Main_Nav_Today"),
            new("weeklyTrends", Loc.Get("Palette_WeeklyTrends")),
            Go("garden", "Main_Nav_Garden"),
            Go("bloop", "Main_Nav_Bloop"),
            Go("pro", "Main_Nav_Pro"),
            Go("about", "Main_Nav_About"),
            Go("settings", "Settings_Title"),
            new("stretch", Loc.Get("Palette_Stretch")),
            new("eye", Loc.Get("Palette_Eye")),
            new("pause", Loc.Get(ctx.Scheduler.ManualHold is null ? "Common_Pause30" : "Common_Resume")),
            new("water", Loc.Get("Palette_Water")),
            new("pause1h", Loc.Get("Palette_Pause1h")),
            new("pauseTomorrow", Loc.Get("Palette_PauseTomorrow")),
            new("sounds", Loc.Get(ctx.Hub.InteractionSounds ? "Home_SoundsOff" : "Home_SoundsOn")),
            new("tour", Loc.Get("Tour_Open")),
            new("whatsNew", Loc.Get("About_WhatsNew")),
            new("feedback", Loc.Get("SendFeedback")),
            new("settings", Loc.Get("Palette_OpenSettings")),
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
