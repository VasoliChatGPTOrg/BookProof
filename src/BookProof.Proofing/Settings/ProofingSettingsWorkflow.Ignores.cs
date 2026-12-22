namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingSettingsWorkflow
{
    private sealed record IgnoreEntry( string Caption, ProofingIgnoreRule? Rule = null, SuppressedProofingOccurrence? Occurrence = null );

    private Task ManageProofingIgnoresAsync() => RunProofingProjectDialogAsync( "manage-ignore",
        async ( session, book, isCurrent, token ) =>
    {
        var entries = State.ProofingIgnoreRules
            .Select( rule => new IgnoreEntry( RuleCaption( rule ), Rule: rule ) )
            .Concat(
                host.Results.Ignored( session ).Select( item => new IgnoreEntry(
                    ControlsText.Format( ProofingText.ProofingTemporaryIgnore, item.Finding.Evidence, item.Finding.Path, item.Finding.Range.Offset ), Occurrence: item ) ) )
            .ToArray();
        var dialog = new ProofingIgnoreDialog( [ .. entries.Select( entry => entry.Caption ) ] );
        if ( await host.ShowAsync<ProofingIgnoreChoice?>( dialog ) is not { } choice || !isCurrent() )
            return;
        var selected = choice.Index >= 0 && choice.Index < entries.Length ? entries[ choice.Index ] : null;
        if ( choice.Action == ProofingIgnoreAction.Reveal )
        {
            if ( selected is not null )
            {
                await RevealIgnoredProofingSourceAsync( book, selected, isCurrent, token );
            }
            return;
        }
        if ( choice.Action != ProofingIgnoreAction.RemoveAll && selected is null )
            return;
        var all = choice.Action == ProofingIgnoreAction.RemoveAll;
        var title = all ? ProofingText.RemoveAllProofingIgnores : ProofingText.RemoveProofingIgnore;
        var confirmation = new ConfirmationDialog( "StudioConfirmRemoveProofingIgnores", StudioClasses.ConfirmChangesDialog, title,
            all ? ProofingText.ConfirmRemoveAllProofingIgnores : ControlsText.Format( ProofingText.ConfirmRemoveOneProofingIgnore, selected!.Caption ),
            ( title, ConfirmationChoice.Discard ) );
        if ( await host.ShowAsync<ConfirmationChoice>( confirmation ) != ConfirmationChoice.Discard || !isCurrent() )
            return;
        RemoveProofingIgnores( all ? entries : [ selected! ] );
    } );

    private void RemoveProofingIgnores( IEnumerable<IgnoreEntry> entries )
    {
        var savedChanged = false;
        foreach ( var entry in entries )
        {
            if ( entry.Rule is { } rule )
            {
                savedChanged |= State.ProofingIgnoreRules.Remove( rule );
            }
            if ( entry.Occurrence is { } occurrence )
            {
                host.Results.Restore( occurrence );
            }
        }
        if ( savedChanged )
        {
            host.Session.Touch();
        }
        host.ClearQueue();
        host.Report( ProofingText.ProofingIgnoresRemoved );
        host.UpdateContentCommands();
    }

    private async Task RevealIgnoredProofingSourceAsync( Book book, IgnoreEntry entry, Func<bool> current, CancellationToken ct )
    {
        var sources = host.ReadRevision( book, entry.Occurrence?.Finding.Path ?? entry.Rule?.Path );
        var defaultLanguage = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var found = await Task.Run( Find, ct );
        if ( !current() )
            return;
        if ( found is null )
        {
            host.Report( ProofingText.IgnoredProofingSourceUnavailable );
            return;
        }
        await host.RevealAsync( new DocumentLocation( BookSide.Revision, found.Path )
        {
            SourceOffset = found.Range.Offset
        } );
        return;

        ProofingDiagnostic? Find()
        {
            if ( entry.Occurrence is not { } occurrence )
            {
                return sources.SelectMany( source => ProofingRun.Inspect( source.Path, source.Text, 0, source.Text.Length, defaultLanguage, new(), ct: ct ) )
                    .FirstOrDefault( finding => entry.Rule!.Matches( finding ) );
            }
            var source = sources.FirstOrDefault().Text;
            return source is not null && ProofingResults.Context( source, occurrence.Finding.Range ) == occurrence.Context ? occurrence.Finding : null;
        }
    }

    private static string RuleCaption( ProofingIgnoreRule rule )
    {
        var scope = rule.Scope switch
        {
            ProofingScopeKind.Selection => ControlsText.OptimizationSelection,
            ProofingScopeKind.Section => ControlsText.RibbonCurrentSection,
            _ => ControlsText.RibbonEntireBook
        };
        return ControlsText.Format( ProofingText.ProofingSavedIgnore, rule.Text, rule.Language ?? ControlsText.NotSpecified, scope, rule.Path ?? ControlsText.RibbonEntireBook );
    }
}
