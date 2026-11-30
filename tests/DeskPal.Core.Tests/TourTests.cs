using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class TourTests
{
    [Fact]
    public void Default_tour_has_10_to_14_stops_with_unique_ids_except_welcome_pair()
    {
        var steps = TourSteps.Default;
        Assert.InRange(steps.Count, 10, 14);
        Assert.Equal(steps.Count, steps.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void Welcome_is_first_and_last_and_only_there()
    {
        var steps = TourSteps.Default;
        Assert.True(steps[0].IsWelcome);
        Assert.True(steps[^1].IsWelcome);
        Assert.Equal(2, steps.Count(s => s.IsWelcome));
    }

    [Fact]
    public void Steps_run_in_order_and_finish_after_the_last()
    {
        var flow = new TourFlow();
        var seen = new List<string> { flow.Current.Id };
        while (!flow.IsLast) { Assert.True(flow.Next()); seen.Add(flow.Current.Id); }
        Assert.Equal(TourSteps.Default.Select(s => s.Id), seen);
        Assert.False(flow.Ended);
        Assert.True(flow.Next());
        Assert.True(flow.Ended);
        Assert.False(flow.Skipped);
        Assert.False(flow.Next());
    }

    [Fact]
    public void Back_stops_at_the_first_step()
    {
        var flow = new TourFlow();
        Assert.False(flow.Back());
        flow.Next();
        flow.Next();
        Assert.True(flow.Back());
        Assert.Equal(1, flow.Index);
    }

    [Fact]
    public void Skip_and_escape_end_the_tour_from_any_step()
    {
        var a = new TourFlow(start: 4);
        a.Skip();
        Assert.True(a.Ended);
        Assert.True(a.Skipped);
        Assert.False(a.Next());
        Assert.False(a.Back());

        var b = new TourFlow();
        b.Escape();
        Assert.True(b.Ended);
        Assert.True(b.Skipped);
    }

    [Fact]
    public void Start_index_is_clamped_and_empty_tour_is_rejected()
    {
        Assert.Equal(TourSteps.Default.Count - 1, new TourFlow(start: 99).Index);
        Assert.Equal(0, new TourFlow(start: -3).Index);
        Assert.Throws<ArgumentException>(() => new TourFlow([]));
    }

    [Fact]
    public void Custom_steps_work()
    {
        var flow = new TourFlow([new("a", null, null, "x"), new("b", "home", null, "x")]);
        Assert.Equal("a", flow.Current.Id);
        flow.Next();
        Assert.True(flow.IsLast);
        Assert.Equal("home", flow.Current.Page);
    }
}
