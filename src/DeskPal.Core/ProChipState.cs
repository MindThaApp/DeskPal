namespace DeskPal.Core;

public enum ProChipKind { Free, Trial, TrialLastDay, Ended, Owned }

public sealed record ProChipInput(ProState Pro, bool SummaryDue, bool Narrow);

// The Pro chip in the title bar beside Pause. It is there in every Pro state, so Pro is always one click away and the
// chip never depends on which tier you are on: a trial counts its days, an ended trial says so until its summary has been
// read, and Free and Owned show the plain "Pro" mark. One action in every state: open the Pro panel (Esc closes it).
// Below the narrow width the chip leaves the bar (Pro stays in the app menu and on Ctrl+5), which is the one other reason
// it can be missing; the title bar then says nothing about Pro and the app menu carries it.
public sealed record ProChipState(ProChipKind Kind, bool InTitleBar, string TextKey, int? TextArg, string TipKey)
{
    public static ProChipState Evaluate(ProChipInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var wide = !input.Narrow;
        var pro = input.Pro;
        if (pro.Tier == ProTier.Trial)
        {
            return pro.TrialDaysLeft <= 1
                ? new(ProChipKind.TrialLastDay, wide, "Pro_Chip_TrialLastDay", null, "Pro_Chip_Tip")
                : new(ProChipKind.Trial, wide, "Pro_Chip_Trial", pro.TrialDaysLeft, "Pro_Chip_Tip");
        }
        if (pro.Tier == ProTier.Owned)
            return new(ProChipKind.Owned, wide, "Pro_Chip_Plain", null, "Pro_Chip_Owned_Tip");
        if (input.SummaryDue)
            return new(ProChipKind.Ended, wide, "Pro_Chip_Ended", null, "Pro_Chip_Tip");
        return new(ProChipKind.Free, wide, "Pro_Chip_Plain", null, "Pro_Chip_Free_Tip");
    }
}
