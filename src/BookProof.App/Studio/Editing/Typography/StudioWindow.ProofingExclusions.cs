namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string ExcludeProofing = "exclude";
    private const string RestoreProofing = "restore";

    private string? EditProofingExclusionsUnavailable() => ProofingOptionsUnavailable() ?? InlineFormattingUnavailable();

    private Task EditProofingExclusionAsync() => RunContentDialogAsync( "proof-no-language",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var dialog = new TextChoiceDialog( UiText.RibbonExcludeSelectionFromProofing,
            [ new( ExcludeProofing, UiText.ProofingExcludeRange ), new( RestoreProofing, UiText.ProofingRestoreRange ) ], UiText.Apply );
        if ( await dialog.ShowDialog<string?>( this ).ConfigureAwait(false) is not { } choice )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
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
