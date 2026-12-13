using System.Globalization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Zotero.Presentation;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    // #387 and #659. A modal choice belongs to the original revision and its library snapshot.
    // One confirmation adds a single Undo step. Closing or choosing a duplicate adds none.
    private static async Task LibraryConfirmation()
    {
        using var store = new PendingCredentialStore();
        using var desktop = ConnectedDesktop();
        var session = await EmptyLibrarySession();
        var original = session.Project.Citations;
        var record = CitationRecords().Items[ 0 ];
        BibliographicItem[]? selection = null;
        var import = new ZoteroLibraryWorkflow( new( desktop, store.Web ),
            () => session,
            ( sources, snapshot ) =>
        {
            Check( sources is [ { Source: ZoteroSource.Desktop } ] && ReferenceEquals( session.Project.Citations, snapshot ) );
            return Task.FromResult( selection );
        } );
        Check( await import.RunAsync( CancellationToken.None ) is null && !session.Dirty );
        selection = [ record ];
        Check( await import.RunAsync( CancellationToken.None ) == string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroRecordsAdded, 1, 0, 0 ) );
        var version = session.ChangeVersion;
        Check( session.Project.Citations.Items.SequenceEqual( selection ) && session.HistoryCount == 1 );
        Check( await import.RunAsync( CancellationToken.None ) == string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroRecordsAdded, 0, 1, 0 ) );
        Check( session.ChangeVersion == version && session.HistoryCount == 1 );
        await session.UndoAsync();
        Check( session.Project.Citations.HasSameContent( original ) );
    }

    // #648 and #659. A late choice must not reach a different revision, even when the exact
    // same EditingSession and CitationLibrary survive the replacement.
    private static async Task SupersededLibrary()
    {
        using var store = new PendingCredentialStore();
        using var desktop = ConnectedDesktop();
        var session = await EmptyLibrarySession();
        var replacement = await CitationBook();
        var original = session.Project.Citations;
        var current = session;
        var import = new ZoteroLibraryWorkflow( new( desktop, store.Web ),
            () => current,
            ( _, _ ) =>
        {
            session.SetBook( BookSide.Revision, replacement );
            return Task.FromResult<BibliographicItem[]?>( [ .. CitationRecords().Items ] );
        } );
        Check( await import.RunAsync( CancellationToken.None ) is null );
        Check( ReferenceEquals( replacement, session.Project.After ) && ReferenceEquals( original, session.Project.Citations ) );
        Check( session.HistoryCount == 0 );

        current = null;
        Check( await import.RunAsync( CancellationToken.None ) is null );
        Check( await RefusedAsync<OperationCanceledException>( () => import.RunAsync( new( canceled: true ) ) ) );
    }

    private static async Task<EditingSession> EmptyLibrarySession() => new( new()
    {
        After = await CitationBook()
    } );

    private static ZoteroConnection ConnectedDesktop() => new( () => true, _ => throw new InvalidOperationException(),
        () => new( new ScriptedTransport( _ => ZoteroAnswer( "[]" ) ) ) );
}
