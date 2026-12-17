using System.Text.Json;
using System.Xml;
using AngleSharp.Css.Parser;
using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{


    // Added with the tabbed EPUB source workspace (7f799be3), without an issue: source edits refresh projections, text
    // corrections go through the replacement DOM and the corrected source remains a well-formed document. Issue #500
    // (TD-53): the last step parsed the source and dropped the result; the parsed root is checked now, so the intent is stated.
    [ Fact( DisplayName = "HTML source edits refresh projections and preserve all other EPUB resources" ) ]
    public async Task HtmlEdits()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var original = book.Resources.ToDictionary( x => x.Key, x => x.Value.ToArray() );
        var source = book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "OCR correction" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        Assert.Contains( "OCR correction", DefaultProjection( book ).Text );
        var reload = await ReloadExportAsync( "edited.epub", book, TestContext.Current.CancellationToken );
        Assert.True( reload.GetDocumentSource( "book.xhtml" ) == source, "Applied source formatting was lost" );
        Assert.True( original.Where( x => x.Key != "book.xhtml" ).All( x => reload.Resources[ x.Key ].SequenceEqual( x.Value ) ), "Unrelated resources changed" );
        var projection = DefaultProjection( book );
        var token = projection.Tokens.First( x => x.Value == "correction" );
        TextEditor.Replace( projection, token.Start, token.Length, "fixed" );
        Assert.True( book.GetDocumentSource( "book.xhtml" ).Contains( "OCR fixed" ), "Text corrections did not use the replacement DOM" );
        CheckXhtmlDocument( book.GetDocumentSource( "book.xhtml" ) );
    }

    [ Fact( DisplayName = "Rejected correction leaves revision and Undo history unchanged" ) ]
    public async Task RejectedCorrections()
    {
        var before = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken );
        var after = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var session = new EditingSession( new ReviewProject
        {
            Before = before,
            After = after
        } );
        var comparison = ComparisonEngine.Compare( before, after, session.Project.Options, ct: TestContext.Current.CancellationToken );
        var rejected = false;
        try
        {
            await session.ReplaceChangeAsync( comparison, comparison.Changes[ 0 ], "\0", ct: TestContext.Current.CancellationToken );
        }
        catch ( Exception e ) when ( e is XmlException or ArgumentException or InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( after, session.Project.After ) && !session.CanUndo );
        Assert.DoesNotContain( after.AllDocuments, d => d.Dirty );
    }
}
