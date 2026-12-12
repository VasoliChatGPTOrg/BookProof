using Vipl.BookProof.App.Dialogs.Coordinates;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string EditionComparisonCommand = "compare-editions";

    private void RegisterEditionComparisonCommand() => _commandRouter.Register( EditionComparisonCommand, ShowEditionComparisonAsync,
        () => RevisionUnavailable() ?? ( Session.Project.References.Schemes.IsEmpty ? ReferenceUiText.ReferenceLocatorsNoSchemes : null ) );

    /// <summary>
    /// Compares editions by canonical references and confirmed correspondences (#609). The dialog compares the committed revision, the
    /// read-only original and the loaded scan, and records or removes correspondences as single Undo steps; the matches it closes with are
    /// shown each in the pane of its own source.
    /// </summary>
    private async Task ShowEditionComparisonAsync()
    {
        var session = Session;
        var scan = session.Project.PdfContent.IsDefaultOrEmpty ? null : _scan.Identity;
        var choice = await _runtime.ReferenceDialogs.EditionComparisonAsync( this, new( session, scan ) );
        UpdateContentCommands();
        if ( choice is null || _closed )
            return;
        if ( !ReferenceEquals( session, Session ) )
        {
            GlobalStatus.Text = ReferenceUiText.EditionComparisonContextChanged;
            return;
        }

        await ShowComparedMatchesAsync( choice );
    }

    /// <summary>
    /// Shows each match in the pane of its source: a text match selected in that book's Code and Design views, a scan match on its first
    /// page. Each pane is positioned on its own, with synchronization held back, so no pane follows another and the panes not named keep
    /// their positions, selections, zoom and modes. A source that changed since the comparison, that is not shown, or whose document has
    /// a pending draft is reported and left as it is.
    /// </summary>
    private async Task ShowComparedMatchesAsync( EditionComparisonChoice choice )
    {
        List<string> shown = [];
        List<string> skipped = [];
        foreach ( var match in choice.Matches )
        {
            var name = EditionComparisonWorkbench.SourceName( match.Witness.Kind );
            if ( match.Witness.Side is not { } side )
            {
                if ( match.Pages.IsEmpty || _scan.PageCount == 0 || _scan.Identity is not { } identity ||
                    !string.Equals( identity, match.Witness.Scan, StringComparison.OrdinalIgnoreCase ) )
                {
                    skipped.Add( UiText.Format( ReferenceUiText.EditionComparisonSourceChanged, name ) );
                    continue;
                }

                await SetLivePdfPageAsync( match.Pages[ 0 ], false );
                shown.Add( name );
                continue;
            }

            if ( RevealComparedSpan( side, match ) is { } reason )
            {
                skipped.Add( UiText.Format( reason, name ) );
                continue;
            }

            shown.Add( name );
        }

        UpdateDocumentStatus();
        QueuePositionStatus();
        var parts = shown.Count == 0 ? skipped : skipped.Prepend( UiText.Format( ReferenceUiText.EditionComparisonShown, choice.Label, string.Join( ", ", shown ) ) );
        GlobalStatus.Text = string.Join( " ", parts );
    }

    /// <summary>Selects a text match in its own pane; the template of the reason it was not shown, or null.</summary>
    private string? RevealComparedSpan( BookSide side, ReferenceWitnessMatch match )
    {
        if ( match.Span is not { } span || !ReferenceEquals( Session.BookFor( side ), match.Witness.Book ) )
            return ReferenceUiText.EditionComparisonSourceChanged;
        if ( Views[ side ].Host is null )
            return ReferenceUiText.EditionComparisonSourceHidden;

        var buffer = Session.Open( side, span.Start.Path );
        if ( buffer.Modified || buffer.Error is not null )
            return ReferenceUiText.EditionComparisonSourceDraft;

        var end = span.End.Path == span.Start.Path ? span.End.Offset : buffer.Draft.Length;
        var block = SourceLocationModel( buffer ).BlockAtAnchor( null, span.Start.Offset );
        DocumentLocation start = new( side, span.Start.Path )
        {
            SourceOffset = span.Start.Offset,
            BlockIndex = block
        };
        using ( _synchronizing.Enter() )
        {
            using ( _restoringLocations.Enter() )
            {
                _ = PositionSynchronizedBook( buffer, start, 0, true, CancellationToken.None );
                var view = State.ViewFor( side, span.Start.Path );
                view.Selection = new( start, start with
                {
                    SourceOffset = end,
                    BlockIndex = null
                } );
                view.SelectionStart = span.Start.Offset;
                view.SelectionEnd = end;
                _syncReading[ side ] = false;
                if ( Views[ side ].Editors.TryGetValue( span.Start.Path, out var code ) )
                {
                    code.Select( span.Start.Offset, end - span.Start.Offset );
                }

                UpdateLayout();
            }
        }

        return null;
    }
}
