using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class WhatsNewPlanTests
{
    [Fact]
    public void Fixed_cards_come_before_new_cards_and_the_count_is_capped()
    {
        var cards = WhatsNewPlan.Cards;
        Assert.InRange(cards.Count, 1, WhatsNewPlan.MaxCards);
        Assert.Equal(cards.OrderBy(c => c.Group).Select(c => c.Key), cards.Select(c => c.Key));
        Assert.Equal(WhatsNewGroup.Fixed, cards[0].Group);
        Assert.Contains(cards, c => c.Group == WhatsNewGroup.New);
        Assert.Equal(cards.Count, cards.Select(c => c.Key).Distinct().Count());
    }

    [Theory]
    [InlineData("", "1.2.0", true, true)]
    [InlineData("1.1.0", "1.2.0", true, true)]
    [InlineData("1.2.0", "1.2.0", true, false)]
    [InlineData("", "1.2.0", false, false)]
    public void Shows_once_per_version_and_never_before_first_run(string seen, string now, bool firstRun, bool expected) =>
        Assert.Equal(expected, WhatsNewPlan.ShouldShow(seen, now, firstRun));
}
