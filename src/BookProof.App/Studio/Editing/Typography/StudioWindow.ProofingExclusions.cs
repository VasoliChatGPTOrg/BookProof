using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string ExcludeProofing = "exclude";
    private const string RestoreProofing = "restore";

    private Task EditProofingExclusionAsync() => ContentEdits.RunDialogAsync( ProofingCorrectionCommands.Exclude,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var dialog = new DialogViewWindow( new TextChoiceDialog( UiText.RibbonExcludeSelectionFromProofing,
            [ new( ExcludeProofing, UiText.ProofingExcludeRange ), new( RestoreProofing, UiText.ProofingRestoreRange ) ], ControlsText.Apply ) );
        if ( await dialog.ShowDialog<string?>( this ) is not { } choice )
            return;
        if ( !work.IsCurrent || !ContentEdits.IsCurrent( context ) )
        {
            GlobalStatus.Text = FormattingText.TypographyContextChanged;
            return;
        }
        var ranges = State.ProofingExclusions;
        var excluded = choice == ExcludeProofing;
        var updated = ProofingExclusion.Change( ranges, input.Source.Buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active, excluded );
        if ( !ranges.SequenceEqual( updated ) )
        {
            State.ProofingExclusions = updated;
            Session.Touch();
        }
        GlobalStatus.Text = excluded ? UiText.ProofingRangeExcluded : UiText.ProofingRangeRestored;
    } );
}
