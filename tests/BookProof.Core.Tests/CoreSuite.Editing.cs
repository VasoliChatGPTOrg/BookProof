using System.Text.Json;
using System.Xml;
using AngleSharp.Css.Parser;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    [ Fact( DisplayName = "Malformed XHTML and non-content source edits are rejected atomically" ) ]
    public async Task MalformedXhtml()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var source = book.GetDocumentSource( "book.xhtml" );
        var dom = book.Documents[ 0 ].Dom;
        foreach ( var invalid in new[]
        {
            "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Unclosed</body></html>",
            "<html><body><p>Missing namespace</p></body></html>"
        }

        )
        {
            var rejected = false;
            try
            {
                await book.ReplaceDocumentSourceAsync( "book.xhtml", invalid, ct: TestContext.Current.CancellationToken );
            }
            catch ( Exception e ) when ( e is XmlException or InvalidDataException )
            {
                rejected = true;
            }

            Assert.True( rejected );
            Assert.True( ReferenceEquals( book.Documents[ 0 ].Dom, dom ) );
            Assert.True( book.GetDocumentSource( "book.xhtml" ) == source );
        }

        await Assert.ThrowsAnyAsync<InvalidOperationException>( () => book.ReplaceDocumentSourceAsync( "book.opf", source, ct: TestContext.Current.CancellationToken ) );
    }

    [ Fact( DisplayName = "Auxiliary XHTML source edits survive project save and export" ) ]
    public async Task AuxiliaryDocuments()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var source = book.GetDocumentSource( "nav.xhtml" ).Replace( "A small editorial test", "Navigation title" );
        await book.ReplaceDocumentSourceAsync( "nav.xhtml", source, ct: TestContext.Current.CancellationToken );
        var project = new ReviewProject
        {
            After = book
        };
        await WithReopenedProjectAsync( project, loaded =>
        {
            var revision = loaded.After!;
            Assert.Equal( source, revision.GetDocumentSource( "nav.xhtml" ) );
            Assert.Single( revision.AuxiliaryDocuments );
        } );
    }

    [ Fact( DisplayName = "HTML source edits normalize legacy encoding declarations for UTF-8 export" ) ]
    public async Task SourceEditHistory()
    {
        var book = await Html( "<p>Old</p>" );
        await book.ReplaceDocumentSourceAsync( "test.html", "<html><head><meta charset='windows-1250'></head><body><p>č ć ш</p></body></html>", ct: TestContext.Current.CancellationToken );
        var reloaded = await ReloadExportAsync( "test.html", book, TestContext.Current.CancellationToken );
        Assert.Equal( "č ć ш", reloaded.Documents[ 0 ].Dom.Body!.TextContent );
    }

    [ Fact( DisplayName = "Shared drafts are atomic, retain invalid source and support Undo/Redo" ) ]
    public async Task SharedDrafts()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var session = RevisionSession( book );
        Assert.True( session.Workspace.Mode == WorkMode.Edit && session.Project.Before is null );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var nav = session.Open( BookSide.Revision, "nav.xhtml" );
        var original = buffer.Baseline;
        session.UpdateDraft( buffer, original.Replace( "OCR error", "Edited text" ) );
        session.UpdateDraft( nav, "<html><broken>" );
        Assert.True( nav.Error is not null && nav.ValidPreview == nav.Baseline );
        await AssertApplyRefusedAsync( session, book );
        Assert.Contains( "Edited text", buffer.Draft );
        nav.Discard();
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "Edited text", session.Project.After!.GetDocumentSource( "book.xhtml" ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == original );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "Edited text", buffer.Draft );
        Assert.True( book.Resources.Where( x => x.Key != "book.xhtml" ).All( x => x.Value.SequenceEqual( session.Project.After!.Resources[ x.Key ] ) ) );
    }

    [ Fact( DisplayName = "PDF mapping never clamps invalid or overflowing indices into a plausible page" ) ]
    public void PdfMappingSafety()
    {
        var first = new PageMarker( "a#one", "1", "a", 0, 0 );
        var second = new PageMarker( "a#two", "2", "a", 10, 1 );
        var pages = new[] { first, second };
        var map = new PageMapping
        {
            Offset = - 4
        };
        Assert.True( map.Resolve( first, pages ) is null );
        map.Offset = int.MaxValue;
        Assert.True( map.Resolve( second, pages ) is null );
        map.Calibrate( first, int.MaxValue );
        Assert.True( map.Resolve( second, pages ) is null );
    }
}
