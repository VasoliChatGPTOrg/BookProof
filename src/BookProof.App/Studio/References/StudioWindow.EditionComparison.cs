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

        EditionComparisonNavigation navigation = new( session,
            () => !_closed && ReferenceEquals( session, Session ),
            side => Views[ side ].Host is not null,
            RevealComparedSpan,
            () => _scan.PageCount == 0 ? null : _scan.Identity,
            page => SetLivePdfPageAsync( page, false ) );
        var status = await navigation.ShowAsync( choice );
        if ( _closed )
            return;

        UpdateDocumentStatus();
        QueuePositionStatus();
        GlobalStatus.Text = status;
    }

    /// <summary>Moves just the selected edition's pane, with synchronization held back.</summary>
    private void RevealComparedSpan( SourceBuffer buffer, int offset, int end )
    {
        var side = buffer.Side;
        var block = SourceLocationModel( buffer ).BlockAtAnchor( null, offset );
        DocumentLocation start = new( side, buffer.Path )
        {
            SourceOffset = offset,
            BlockIndex = block
        };
        using ( _synchronizing.Enter() )
        {
            using ( _restoringLocations.Enter() )
            {
                _ = PositionSynchronizedBook( buffer, start, 0, true, CancellationToken.None );
                var view = State.ViewFor( side, buffer.Path );
                view.Selection = new( start, start with
                {
                    SourceOffset = end,
                    BlockIndex = null
                } );
                view.SelectionStart = offset;
                view.SelectionEnd = end;
                _syncReading[ side ] = false;
                if ( Views[ side ].Editors.TryGetValue( buffer.Path, out var code ) )
                {
                    code.Select( offset, end - offset );
                }

                UpdateLayout();
            }
        }
    }
}
