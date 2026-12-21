using System.Globalization;
using System.Net;
using Vipl.BookProof.Core;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.Presentation;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #687, transferred from #394: "re-read selected provider metadata only when explicitly requested, compare snapshots and show
    // missing/deleted/changed entries ... handle partial provider failures without stale destructive writes". The command reads only
    // the project's Zotero records, live from the connected sources (Zotero Desktop first, the web API for a library the desktop
    // refuses), shows every comparison before anything changes, and replaces only the changed snapshots as one Undo step.
    [ Fact( DisplayName = "Updating Zotero records compares them live across sources and changes only confirmed, changed snapshots" ) ]
    public async Task UpdateRecordsFromSources()
    {
        using var api = new SimulatedZoteroWeb();
        List<Uri> desktopRequests = [];
        using var desktop = new ZoteroConnection( () => true,
            _ =>
{
},
            () => new( new ScriptedTransport( request =>
        {
            desktopRequests.Add( request.RequestUri! );
            return request.RequestUri!.AbsolutePath.EndsWith( "/users/0/items", StringComparison.Ordinal )
                ? ZoteroAnswer( ZoteroItemsPage, 4 )
                : ZoteroAnswer( "Local API is not enabled for this library", status: HttpStatusCode.Forbidden );
        } ) ) );
        using var web = UnsavedWebConnection( api );
        await web.ConnectAsync( SimulatedZoteroWeb.ValidKey, false, TestContext.Current.CancellationToken );
        api.Requests.Clear();

        var session = await EmptyLibrarySession();
        var kant = Saved( "user:7001", "KANT1781", "Kritik" );
        var gone = Saved( "user:7001", "GONE0001", "Deleted in Zotero" );
        var seminar = Saved( "group:88", "REC00002", "Old title" );
        var archive = Saved( "group:120", "ARCH0001", "Archive" );
        BibliographicItem imported = new( new( "bibtex", "references.bib", "andric1945" ), new()
        {
            Title = "Na Drini ćuprija",
            Type = "book"
        } );
        session.ChangeCitations( session.Project.Citations, session.Project.Citations with
        {
            Items = [ kant, gone, seminar, archive, imported ]
        } );
        var saved = session.Project.Citations;
        var history = session.HistoryCount;

        ReferenceMetadataRefresh? shown = null;
        var accept = false;
        var update = new ZoteroMetadataRefreshWorkflow( new( desktop, web ), () => session, refresh =>
        {
            shown = refresh;
            return Task.FromResult( accept );
        } );
        Assert.Null( await update.RunAsync( TestContext.Current.CancellationToken ) );
        Assert.True( ReferenceEquals( saved, session.Project.Citations ) && session.HistoryCount == history, "Closing the comparison changed the project" );
        Assert.True( shown!.Changes.Select( change => ( change.Saved, change.Status ) ).SequenceEqual( [
            ( kant, ReferenceMetadataStatus.Changed ),
            ( gone, ReferenceMetadataStatus.Missing ),
            ( seminar, ReferenceMetadataStatus.Changed ),
            ( archive, ReferenceMetadataStatus.Unavailable ) ] ),
            "A record was compared wrongly, or a file record was read" );
        Assert.True( shown.Changes[ 3 ].Failure == ReferenceProviderStatus.InvalidResponse, "An unreadable library does not say why" );
        Assert.Contains( ZoteroUiText.ZoteroFieldTitle, ZoteroMetadataDialog.Describe( shown.Changes[ 0 ] ), StringComparison.Ordinal );
        Assert.Equal( ZoteroUiText.ZoteroMetadataMissing, ZoteroMetadataDialog.Describe( shown.Changes[ 1 ] )[ ^ ZoteroUiText.ZoteroMetadataMissing.Length .. ] );
        Assert.DoesNotContain( api.Requests, request => request.Address.AbsolutePath.StartsWith( "/users/", StringComparison.Ordinal ) );
        Assert.Contains( api.Requests, request => request.Address.AbsolutePath == "/groups/88/items" );
        Assert.DoesNotContain( desktopRequests.Concat( api.Requests.Select( request => request.Address ) ), address => address.AbsoluteUri.Contains( "references.bib", StringComparison.Ordinal ) );

        accept = true;
        Assert.Equal( string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroMetadataUpdated, 2, 1, 1 ), await update.RunAsync( TestContext.Current.CancellationToken ) );
        Assert.Equal( history + 1, session.HistoryCount );
        var items = session.Project.Citations.Items;
        Assert.True( items[ 0 ].Metadata.Title == "Kritik der reinen Vernunft" && items[ 0 ].Version == "41" && items[ 2 ].Metadata.Title == "Record 2",
            "A changed record was not replaced by what Zotero holds" );
        Assert.True( ReferenceEquals( items[ 1 ], gone ) && ReferenceEquals( items[ 3 ], archive ) && ReferenceEquals( items[ 4 ], imported ),
            "A missing, unread or imported record lost its saved snapshot" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.HasSameContent( saved ) );
        return;

        static BibliographicItem Saved( string library, string key, string title ) => new( new( "zotero", library, key ), new()
        {
            Title = title,
            Type = "book"
        }, "1" );
    }

    // #687 and #648. The command reads nothing without a Zotero record or a connected source, and a comparison confirmed after its
    // revision was replaced changes neither revision.
    [ Fact( DisplayName = "Updating Zotero records needs Zotero records, a source and the revision that was read" ) ]
    public async Task UpdateRecordsRefusals()
    {
        using var store = new PendingCredentialStore();
        var answered = 0;
        var connected = true;
        using var desktop = new ZoteroConnection( () => connected, _ =>
        {
        }, () => new( new ScriptedTransport( _ =>
        {
            answered ++;
            return ZoteroAnswer( ZoteroItemsPage, 4 );
        } ) ) );
        var session = await EmptyLibrarySession();
        var confirmations = 0;
        var update = new ZoteroMetadataRefreshWorkflow( new( desktop, store.Web ), () => session, Confirm );
        Assert.Equal( ZoteroUiText.ZoteroMetadataNoRecords, await update.RunAsync( TestContext.Current.CancellationToken ) );

        session.ChangeCitations( session.Project.Citations,
            session.Project.Citations with
            {
                Items = [ new( new( "zotero", "user:7001", "KANT1781" ), new()
            {
                Title = "Kritik",
                Type = "book"
            }, "1" ) ]
            } );
        connected = false;
        Assert.Equal( ZoteroUiText.ZoteroConnectFirst, await update.RunAsync( TestContext.Current.CancellationToken ) );
        Assert.True( answered == 0 && confirmations == 0, "A source was read or a comparison shown without records or a connection" );

        connected = true;
        var replacement = await CitationBook();
        var saved = session.Project.Citations;
        var superseded = new ZoteroMetadataRefreshWorkflow( new( desktop, store.Web ), () => session, _ =>
        {
            session.SetBook( BookSide.Revision, replacement );
            return Task.FromResult( true );
        } );
        Assert.Null( await superseded.RunAsync( TestContext.Current.CancellationToken ) );
        Assert.Same( replacement, session.Project.After );
        Assert.Same( saved, session.Project.Citations );
        // Replacing the revision starts its own history; the late confirmation adds no step to it.
        Assert.Equal( 0, session.HistoryCount );
        Assert.True( await RefusedAsync<OperationCanceledException>( () => update.RunAsync( new( canceled: true ) ) ) );
        return;

        Task<bool> Confirm( ReferenceMetadataRefresh _ )
        {
            confirmations ++;
            return Task.FromResult( true );
        }
    }
}
