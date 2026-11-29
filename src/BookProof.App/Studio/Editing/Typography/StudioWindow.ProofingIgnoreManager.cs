using BookProof.App.Dialogs.Proofing;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private sealed record IgnoreEntry( string Caption, ProofingIgnoreRule? Rule = null, SuppressedProofingOccurrence? Occurrence = null );

    private Task ManageProofingIgnoresAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "manage-ignore" ) )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var book = session.Project.After!;
        var entries = State.ProofingIgnoreRules
            .Select( rule => new IgnoreEntry( RuleCaption( rule ), Rule: rule ) )
            .Concat(
                ReferenceEquals( session, _ignoredOccurrenceSession ) ? _ignoredOccurrences.Select( item => new IgnoreEntry(
                    UiText.Format( UiText.ProofingTemporaryIgnore, item.Finding.Evidence, item.Finding.Path, item.Finding.Range.Offset ), Occurrence: item ) ) : [] )
            .ToArray();
        var dialog = new ProofingIgnoreDialog( entries.Select( entry => entry.Caption ).ToArray() );
        if ( await dialog.ShowDialog<ProofingIgnoreChoice?>( this ) is not { } choice || !Current() )
            return;
        var selected = choice.Index >= 0 && choice.Index < entries.Length ? entries[ choice.Index ] : null;
        if ( choice.Action == ProofingIgnoreAction.Reveal )
        {
            if ( selected is not null )
            {
                await RevealIgnoredProofingSourceAsync( book, selected, Current, work.Token );
            }
            return;
        }
        if ( choice.Action != ProofingIgnoreAction.RemoveAll && selected is null )
            return;
        var all = choice.Action == ProofingIgnoreAction.RemoveAll;
        var title = all ? UiText.RemoveAllProofingIgnores : UiText.RemoveProofingIgnore;
        var confirmation = new ConfirmationDialog( "StudioConfirmRemoveProofingIgnores", "studio-confirm-changes-dialog", title,
            all ? UiText.ConfirmRemoveAllProofingIgnores : UiText.Format( UiText.ConfirmRemoveOneProofingIgnore, selected!.Caption ),
            ( title, ConfirmationChoice.Discard ) );
        if ( await confirmation.ShowDialog<ConfirmationChoice>( this ) != ConfirmationChoice.Discard || !Current() )
            return;
        RemoveProofingIgnores( all ? entries : [ selected! ] );

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && ReferenceEquals( book, Session.Project.After ) &&
            version == session.ChangeVersion;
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
                _ignoredOccurrences.Remove( occurrence );
            }
        }
        if ( savedChanged )
        {
            Session.Touch();
        }
        _proofingQueue = null;
        _activeProofingIssue = null;
        GlobalStatus.Text = UiText.ProofingIgnoresRemoved;
        UpdateContentCommands();
    }

    private async Task RevealIgnoredProofingSourceAsync( Book book, IgnoreEntry entry, Func<bool> current, CancellationToken ct )
    {
        var sources = CaptureRevisionTextSources( book, entry.Occurrence?.Finding.Path ?? entry.Rule?.Path );
        var defaultLanguage = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var found = await Task.Run( () => Find(), ct );
        if ( !current() )
            return;
        if ( found is null )
        {
            GlobalStatus.Text = UiText.IgnoredProofingSourceUnavailable;
            return;
        }
        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, found.Path )
        {
            SourceOffset = found.Range.Offset
        } );

        ProofingDiagnostic? Find()
        {
            if ( entry.Occurrence is { } occurrence )
            {
                var source = sources.FirstOrDefault().Text;
                return source is not null && ProofingContext( source, occurrence.Finding.Range ) == occurrence.Context ? occurrence.Finding : null;
            }
            return sources.SelectMany( source => ProofingRun.Inspect( source.Path, source.Text, 0, source.Text.Length, defaultLanguage, new(), ct ) )
                .FirstOrDefault( finding => entry.Rule!.Matches( finding ) );
        }
    }

    private static string RuleCaption( ProofingIgnoreRule rule )
    {
        var scope = rule.Scope switch
        {
            ProofingScopeKind.Selection => UiText.OptimizationSelection,
            ProofingScopeKind.Section => UiText.RibbonCurrentSection,
            _ => UiText.RibbonEntireBook
        };
        return UiText.Format( UiText.ProofingSavedIgnore, rule.Text, rule.Language ?? UiText.NotSpecified, scope, rule.Path ?? UiText.RibbonEntireBook );
    }
}
