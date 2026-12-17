using Vipl.BookProof.DocumentModel.Localization;
using Vipl.BookProof.StyleEngine.Localization;
using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.StyleEngine.Tests;

public sealed partial class StyleSuite
{
    [ Fact( DisplayName = "Aligning and retagging selected paragraphs writes one managed alignment class and keeps attributes, refuses other tags and the Original, and undoes each in one step" ) ]
    public async Task ParagraphAlignment()
    {
        var book = await ContentsBook( ContentsNavigation );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var chapter = book.GetDocumentSource( "a.xhtml" );
        await session.AlignParagraphsAsync( Selected(), [ 1 ], "center", ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        var centered = Detail().Attribute( "class" )!.Value;
        Assert.True( centered.Split( ' ' ).All( token => token.StartsWith( "bp-d-", StringComparison.Ordinal ) )
            && Book.Decode( after.Resources[ DirectSheet( after ) ] ).Contains( "text-align: center;", StringComparison.Ordinal ),
            "The paragraph did not take the managed alignment class and its rule" );
        await session.AlignParagraphsAsync( Selected(), [ 1 ], "justify", ct: TestContext.Current.CancellationToken );
        var justified = Detail().Attribute( "class" )!.Value;
        Assert.True( justified != centered
            && DirectValue( session.Project.After!, "#detail", CssProperties.TextAlign ) == "justify", "A new alignment did not replace the earlier alignment class" );
        await session.RetagParagraphsAsync( Selected(), [ 1 ], "h2", ct: TestContext.Current.CancellationToken );
        Assert.True( Detail() is { Name.LocalName: "h2" } heading
            && ( string? ) heading.Attribute( "class" ) == justified
            && heading.Value == "Detail", "Retagging lost the paragraph's attributes or content" );
        Assert.True( await ParagraphChangeRefusal( () => session.RetagParagraphsAsync( Selected(), [ 1 ], "div", ct: TestContext.Current.CancellationToken ) ) == StyleEngineErrors.UnsupportedParagraphStyleTag, "An unsupported tag was written" );
        Assert.True( await ParagraphChangeRefusal( () => session.AlignParagraphsAsync( Selected() with
        {
            Side = BookSide.Original
        }, [ 1 ], "left", ct: TestContext.Current.CancellationToken ) ) == ProjectsErrors.TheOriginalIsReadOnly,
            "The Original was aligned" );
        Assert.True( await ParagraphChangeRefusal( () => session.AlignParagraphsAsync( Selected(), [ 9 ], "left", ct: TestContext.Current.CancellationToken ) ) == DocumentModelErrors.TheSelectedParagraphNoLongerExists, "A missing paragraph was aligned" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( Detail() is { Name.LocalName: "p" }
            && ( string? ) Detail().Attribute( "class" ) == justified, "Undo did not restore the paragraph tag alone" );
        await UndoTwoEditsAsync( session, TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter, "Undo did not restore the document" );
        return;
        ParagraphSelection Selected() => new( BookSide.Revision, "a.xhtml", 1, session.Open( BookSide.Revision, "a.xhtml" ).Revision );
        XElement Detail() => XDocument.Parse( session.Project.After!.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "detail" );
        async Task<string?> ParagraphChangeRefusal( Func<Task> change )
        {
            try
            {
                await change();
            }
            catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
            {
                return error.Message;
            }

            return null;
        }
    }
}
