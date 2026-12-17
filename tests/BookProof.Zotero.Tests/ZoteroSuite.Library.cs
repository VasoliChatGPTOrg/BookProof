using System.Globalization;
using Vipl.BookProof.Core;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.Presentation;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #387 and #659. A modal choice belongs to the original revision and its library snapshot.
    // One confirmation adds a single Undo step. Closing or choosing a duplicate adds none.
    [ Fact( DisplayName = "Zotero library imports require confirmation and keep one Undo step for each change" ) ]
    public async Task LibraryConfirmation()
    {
        using var store = new PendingCredentialStore();
        using var desktop = ConnectedDesktop();
        var session = await EmptyLibrarySession();
        var original = session.Project.Citations;
        var record = LibraryRecord( "personal" );
        BibliographicItem[]? selection = null;
        List<( bool DesktopOnly, CitationLibrary Expected, CitationLibrary Actual )> prompts = [];
        var import = new ZoteroLibraryWorkflow( new( desktop, store.Web ),
            () => session,
            ( sources, snapshot ) =>
        {
            prompts.Add( ( sources is [ { Source: ZoteroSource.Desktop } ], session.Project.Citations, snapshot ) );
            return Task.FromResult( selection );
        } );
        Assert.True( await import.RunAsync( CancellationToken.None ) is null && !session.Dirty );
        selection = [ record ];
        Assert.True( await import.RunAsync( CancellationToken.None ) == string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroRecordsAdded, 1, 0, 0 ) );
        var version = session.ChangeVersion;
        Assert.True( session.Project.Citations.Items.SequenceEqual( selection ) && session.HistoryCount == 1 );
        Assert.True( await import.RunAsync( CancellationToken.None ) == string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroRecordsAdded, 0, 1, 0 ) );
        Assert.True( session.ChangeVersion == version && session.HistoryCount == 1 );
        Assert.Equal( 3, prompts.Count );
        foreach ( var prompt in prompts )
        {
            Assert.True( prompt.DesktopOnly );
            Assert.Same( prompt.Expected, prompt.Actual );
        }
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.HasSameContent( original ) );
    }

    // #648 and #659. A late choice must not reach a different revision, even when the exact
    // same EditingSession and CitationLibrary survive the replacement.
    [ Fact( DisplayName = "A Zotero library choice cannot change another revision of the same session" ) ]
    public async Task SupersededLibrary()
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
            return Task.FromResult<BibliographicItem[]?>( [ LibraryRecord( "personal" ), LibraryRecord( "shared" ) ] );
        } );
        Assert.True( await import.RunAsync( CancellationToken.None ) is null );
        Assert.True( ReferenceEquals( replacement, session.Project.After ) && ReferenceEquals( original, session.Project.Citations ) );
        Assert.Equal( 0, session.HistoryCount );
        current = null;
        Assert.True( await import.RunAsync( CancellationToken.None ) is null );
        Assert.True( await RefusedAsync<OperationCanceledException>( () => import.RunAsync( new( canceled: true ) ) ) );
    }

    private static BibliographicItem LibraryRecord( string library ) => new( new( "zotero", library, "A" ), new()
    {
        Title = "О читању",
        Type = "book"
    }, "7" );

    private static async Task<EditingSession> EmptyLibrarySession() => new( new()
    {
        After = await CitationBook()
    } );

    private static ZoteroConnection ConnectedDesktop() => new( () => true, _ => throw new InvalidOperationException(), () => new( new ScriptedTransport( _ => ZoteroAnswer( "[]" ) ) ) );
}
