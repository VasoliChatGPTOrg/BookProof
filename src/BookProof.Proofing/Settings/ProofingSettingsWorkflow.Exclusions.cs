namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingSettingsWorkflow
{
    private const string ExcludeRange = "exclude";
    private const string RestoreRange = "restore";

    /// <summary>Excludes the selected source range from the project's proofing, or restores it. The book does not change.</summary>
    public Task EditExclusionAsync() => host.WithSelectionAsync( ProofingCorrectionCommands.Exclude,
        async ( target, current, _ ) =>
    {
        TextChoiceDialog dialog = new( ProofingText.RibbonExcludeSelectionFromProofing,
            [ new( ExcludeRange, ProofingText.ProofingExcludeRange ), new( RestoreRange, ProofingText.ProofingRestoreRange ) ], ControlsText.Apply );
        if ( await host.ShowAsync<string?>( dialog ) is not { } choice )
            return;
        if ( !current() )
        {
            host.Report( host.ContextChanged );
            return;
        }
        var ranges = State.ProofingExclusions;
        var excluded = choice == ExcludeRange;
        var updated = ProofingRanges.Change( ranges, target.Path, target.Text, target.Anchor, target.Active, excluded );
        if ( !ranges.SequenceEqual( updated ) )
        {
            State.ProofingExclusions = updated;
            host.Session.Touch();
        }
        host.Report( excluded ? ProofingText.ProofingRangeExcluded : ProofingText.ProofingRangeRestored );
    } );
}
