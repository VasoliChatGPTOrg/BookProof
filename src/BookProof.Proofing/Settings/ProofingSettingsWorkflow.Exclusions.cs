namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingSettingsWorkflow
{
    private const string ExcludeRange = "exclude";
    private const string RestoreRange = "restore";

    /// <summary>Excludes the selected source range from the project's proofing, or restores it. The book does not change.</summary>
    public Task EditExclusionAsync() => host.RunAtSelectionAsync( ProofingCorrectionCommands.Exclude,
        async edit =>
    {
        TextChoiceDialog dialog = new( ProofingText.RibbonExcludeSelectionFromProofing,
            [ new( ExcludeRange, ProofingText.ProofingExcludeRange ), new( RestoreRange, ProofingText.ProofingRestoreRange ) ], ControlsText.Apply );
        if ( await host.ShowAsync<string?>( dialog ) is not { } choice || !edit.CanApply( ControlsText.TypographyContextChanged ) )
            return;
        var ranges = State.ProofingExclusions;
        var excluded = choice == ExcludeRange;
        var updated = ProofingRanges.Change( ranges, edit.Buffer.Path, edit.Text, edit.Anchor, edit.Active, excluded );
        if ( !ranges.SequenceEqual( updated ) )
        {
            State.ProofingExclusions = updated;
            host.Session.Touch();
        }
        edit.Report( excluded ? ProofingText.ProofingRangeExcluded : ProofingText.ProofingRangeRestored );
    } );
}
