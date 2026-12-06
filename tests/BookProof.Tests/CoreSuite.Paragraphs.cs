using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ParagraphCommandChecks()
    {
        await Test( "Aligning and retagging selected paragraphs writes one managed alignment class and keeps attributes, refuses other tags and the Original, and undoes each in one step",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var chapter = book.GetDocumentSource( "a.xhtml" );

                await session.AlignParagraphsAsync( Selected(), [ 1 ], "center" ).ConfigureAwait( false );
                var after = session.Project.After!;
                var centered = Detail().Attribute( "class" )!.Value;
                Check( centered.Split( ' ' ).All( token => token.StartsWith( "bp-d-", StringComparison.Ordinal ) )
                       && Book.Decode( after.Resources[ DirectSheet( after ) ] ).Contains( "text-align: center;", StringComparison.Ordinal ),
                    "The paragraph did not take the managed alignment class and its rule" );
                await session.AlignParagraphsAsync( Selected(), [ 1 ], "justify" ).ConfigureAwait( false );
                var justified = Detail().Attribute( "class" )!.Value;
                Check( justified != centered && DirectValue( session.Project.After!, "#detail", CssProperties.TextAlign ) == "justify", "A new alignment did not replace the earlier alignment class" );

                await session.RetagParagraphsAsync( Selected(), [ 1 ], "h2" ).ConfigureAwait( false );
                Check( Detail() is { Name.LocalName: "h2" } heading && ( string? ) heading.Attribute( "class" ) == justified && heading.Value == "Detail",
                    "Retagging lost the paragraph's attributes or content" );

                Check( await ParagraphChangeRefusal( () => session.RetagParagraphsAsync( Selected(), [ 1 ], "div" ) ).ConfigureAwait( false ) == ErrorText.UnsupportedParagraphStyleTag, "An unsupported tag was written" );
                Check( await ParagraphChangeRefusal( () => session.AlignParagraphsAsync( Selected() with
                {
                    Side = BookSide.Original
                }, [ 1 ], "left" ) ).ConfigureAwait( false ) == ErrorText.TheOriginalIsReadOnly, "The Original was aligned" );
                Check( await ParagraphChangeRefusal( () => session.AlignParagraphsAsync( Selected(), [ 9 ], "left" ) ).ConfigureAwait( false ) == ErrorText.TheSelectedParagraphNoLongerExists, "A missing paragraph was aligned" );

                await session.UndoAsync().ConfigureAwait( false );
                Check( Detail() is { Name.LocalName: "p" } && ( string? ) Detail().Attribute( "class" ) == justified, "Undo did not restore the paragraph tag alone" );
                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter, "Undo did not restore the document" );
                return;

                ParagraphSelection Selected() => new( BookSide.Revision, "a.xhtml", 1, session.Open( BookSide.Revision, "a.xhtml" ).Revision );

                XElement Detail() => XDocument.Parse( session.Project.After!.GetDocumentSource( "a.xhtml" ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "detail" );

                async Task<string?> ParagraphChangeRefusal( Func<Task> change )
                {
                    try
                    {
                        await change().ConfigureAwait( false );
                    }
                    catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
                    {
                        return error.Message;
                    }
                    return null;
                }
            } ).ConfigureAwait( false );
    }
}
