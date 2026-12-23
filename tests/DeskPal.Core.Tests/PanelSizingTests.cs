using Xunit;

namespace DeskPal.Core.Tests;

// The tray panels size their window, read back what they got and go again. Whatever Windows answers, that has to end.
public class PanelSizingTests
{
    // Stands in for the window: Answer turns the asked size into the outer size and the frame it really has.
    private sealed class Host(Func<int, int, int, (int OuterW, int OuterH, int FrameW, int FrameH)> answer)
    {
        private const int Cap = 60;

        public readonly PanelSizing Sizing = new();
        public int ContentHeight = 500;
        public int Room = 1000;
        public int Moves;
        public int OuterW, OuterH, ClientW, ClientH;

        public void Layout()
        {
            Sizing.BeginLayout();
            int w, h;
            do
            {
                w = 340;
                h = Math.Min(ContentHeight + Sizing.FrameHeight, Room);
                Moves++;
                var (ow, oh, fw, fh) = answer(Moves, w, h);
                (OuterW, OuterH, ClientW, ClientH) = (ow, oh, ow - fw, oh - fh);
            }
            while (Sizing.AnotherPass(w, h, OuterW, OuterH, ClientW, ClientH) && Moves < Cap);
        }

        // One layout update of the open panel, as XAML raises them again and again.
        public void LayoutUpdated()
        {
            // What a grid with a scroller in it reports: never more than the client area, the rest is hidden by the scroller.
            var own = PanelContent.OwnHeight(Math.Min(ContentHeight, ClientH), ClientH, ClientH, Math.Max(0, ContentHeight - ClientH));
            if (Sizing.NeedsCorrection((int)own, Room, OuterW, OuterH, ClientW, ClientH)) Layout();
        }
    }

    [Fact]
    public void FirstLayout_LearnsTheFrame_AndTheClientAreaHoldsTheWholeContent()
    {
        var host = new Host((_, w, h) => (w, h, 14, 7));
        host.Layout();
        Assert.Equal(2, host.Moves);
        Assert.Equal(500, host.ClientH);

        host.Layout();
        Assert.Equal(3, host.Moves);
    }

    [Fact]
    public void FrameThatAlternates_EndsAfterAFewPasses()
    {
        var host = new Host((n, w, h) => (w, h, 14, n % 2 == 0 ? 7 : 11));
        host.Layout();
        Assert.InRange(host.Moves, 1, PanelSizing.MaxPasses);
    }

    [Fact]
    public void WindowsAlwaysChangesTheSize_EndsAfterAFewPasses()
    {
        var host = new Host((n, w, h) => (w + n, h + n, 14, 7));
        host.Layout();
        Assert.InRange(host.Moves, 1, PanelSizing.MaxPasses);
    }

    // The move lands on a monitor with another scale: Windows rescales the window once, the next request sticks.
    [Fact]
    public void MoveToAMonitorWithAnotherScale_EndsAtTheAskedSize()
    {
        var host = new Host((n, w, h) => n == 1 ? (w * 3 / 2, h * 3 / 2, 14, 7) : (w, h, 14, 7));
        host.Layout();
        Assert.Equal(2, host.Moves);
        Assert.Equal((340, 507, 500), (host.OuterW, host.OuterH, host.ClientH));
    }

    // A menu that stays open for a long time: a countdown, a hold line and the resume row come and go.
    [Fact]
    public void ManyTextChangesWhileOpen_AreAllFollowed()
    {
        var host = new Host((_, w, h) => (w, h, 14, 7));
        host.Sizing.Open();
        host.Layout();
        for (var i = 1; i <= 12; i++)
        {
            host.ContentHeight = 500 + (i % 3) * 16;
            host.LayoutUpdated();
            host.LayoutUpdated();
            Assert.True(host.ClientH == host.ContentHeight, $"change {i}: the client area is {host.ClientH}, the content {host.ContentHeight}");
        }
    }

    [Fact]
    public void WindowThatNeverFits_IsLeftAloneAfterAFewCorrections()
    {
        var host = new Host((_, w, h) => (w, h + 5, 14, 7));
        host.Sizing.Open();
        host.Layout();
        for (var i = 0; i < 40; i++) host.LayoutUpdated();
        Assert.InRange(host.Moves, 1, PanelSizing.MaxPasses);
    }

    [Fact]
    public void ContentThatNeverSettles_StopsAfterThreeCorrectionsInARow()
    {
        var host = new Host((_, w, h) => (w, h, 14, 7));
        host.Sizing.Open();
        host.Layout();
        var before = host.Moves;
        for (var i = 1; i <= 40; i++)
        {
            host.ContentHeight = 500 + i;
            host.LayoutUpdated();
        }
        Assert.Equal(PanelSizing.MaxCorrections, host.Moves - before);
    }

    [Fact]
    public void ContentThatScrolled_AndGotShorter_LeavesNoEmptyArea()
    {
        var host = new Host((_, w, h) => (w, h, 14, 7)) { ContentHeight = 1500 };
        host.Sizing.Open();
        host.Layout();
        Assert.Equal(1000, host.OuterH);
        var before = host.Moves;
        for (var i = 0; i < 5; i++) host.LayoutUpdated();
        Assert.Equal(before, host.Moves);

        host.ContentHeight = 400;
        host.LayoutUpdated();
        Assert.Equal((407, 400), (host.OuterH, host.ClientH));
    }

    [Fact]
    public void ContentThatGrowsPastTheRoom_TakesAllOfIt_AndStaysThere()
    {
        var host = new Host((_, w, h) => (w, h, 14, 7));
        host.Sizing.Open();
        host.Layout();
        host.ContentHeight = 1500;
        for (var i = 0; i < 10; i++) host.LayoutUpdated();
        Assert.Equal(1000, host.OuterH);
        Assert.Equal(3, host.Moves);
    }

    [Theory]
    [InlineData(400, 400, 400, 0, 400)]  // fits
    [InlineData(380, 400, 400, 0, 380)]  // shorter than the window
    [InlineData(400, 416, 400, 0, 416)]  // grew: arranged past the client area
    [InlineData(400, 400, 400, 16, 416)] // grew: the scroller hides the rest
    [InlineData(400, 400.3, 400, 0, 400)] // rounding is not growth
    public void OwnHeight_SeesWhatTheClientAreaHides(double desired, double actual, double client, double hidden, double expected) =>
        Assert.Equal(expected, PanelContent.OwnHeight(desired, actual, client, hidden));
}
