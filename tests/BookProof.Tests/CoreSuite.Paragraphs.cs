using System.Xml.Linq;
using BookProof.Core.Localization;

internal sealed partial class CoreSuite
{
    private async Task ParagraphCommandChecks()
    {
        await Test( "Aligning and retagging selected paragraphs writes one managed alignment class and keeps attributes, refuses other tags and the Original, and undoes each in one step",
            async () =>
        {
            var book = await ContentsBook( ContentsNavigation );
            var session = new EditingSession( new ReviewProject
            {
                After = book
            } );
            var chapter = book.GetDocumentSource( "a.xhtml" );
            ParagraphSelection Selected() => new( BookSide.Revision, "a.xhtml", 1, session.Open( BookSide.Revision, "a.xhtml" ).Revision );
            XElement Detail() => XDocument.Parse( session.Project.After!.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "detail" );

            await session.AlignParagraphsAsync( Selected(), [ 1 ], "center" );
            var after = session.Project.After!;
            Check( ( string? ) Detail().Attribute( "class" ) == "bp-align-center"
                && after.StylesheetPaths.Any( path => Book.Decode( after.Resources[ path ] ).Contains( ".bp-align-center {\n  text-align: center;\n}", StringComparison.Ordinal ) ),
                "The paragraph did not take the managed alignment class and its rule" );
            await session.AlignParagraphsAsync( Selected(), [ 1 ], "justify" );
            Check( ( string? ) Detail().Attribute( "class" ) == "bp-align-justify", "A new alignment did not replace the earlier alignment class" );

            await session.RetagParagraphsAsync( Selected(), [ 1 ], "h2" );
            Check( Detail() is { Name.LocalName: "h2" } heading && ( string? ) heading.Attribute( "class" ) == "bp-align-justify" && heading.Value == "Detail",
                "Retagging lost the paragraph's attributes or content" );

            async Task<string?> Refusal( Func<Task> change )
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
            Check( await Refusal( () => session.RetagParagraphsAsync( Selected(), [ 1 ], "div" ) ) == ErrorText.UnsupportedParagraphStyleTag, "An unsupported tag was written" );
            Check( await Refusal( () => session.AlignParagraphsAsync( Selected() with
            {
                Side = BookSide.Original
            }, [ 1 ], "left" ) ) == ErrorText.TheOriginalIsReadOnly, "The Original was aligned" );
            Check( await Refusal( () => session.AlignParagraphsAsync( Selected(), [ 9 ], "left" ) ) == ErrorText.TheSelectedParagraphNoLongerExists, "A missing paragraph was aligned" );

            await session.UndoAsync();
            Check( Detail() is { Name.LocalName: "p" } && ( string? ) Detail().Attribute( "class" ) == "bp-align-justify", "Undo did not restore the paragraph tag alone" );
            await session.UndoAsync();
            await session.UndoAsync();
            Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter, "Undo did not restore the document" );
        } );
    }
}
