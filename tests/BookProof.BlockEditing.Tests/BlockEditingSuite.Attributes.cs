using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.BlockEditing.Tests;

// #650 and #667. Preserve the original CoreSuite.AttributeEditing cases and assertions with their owner.
internal sealed partial class BlockEditingSuite
{
    private async Task AttributeEditing()
    {
        await Test( "Attribute editing renames an ID with every link and ID reference to it, keeps IDs unique, refuses a referenced ID's removal and unpermitted attributes, and undoes as one step",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation );
                await book.ReplaceDocumentSourceAsync( "a.xhtml",
                    "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1 id='top'>A</h1><p id='detail' class='body-text' title='Old'>Detail</p><p aria-describedby='detail'>See <a href='#detail'>it</a>.</p></body></html>" );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var chapter = book.GetDocumentSource( "a.xhtml" );
                var navigation = book.GetDocumentSource( "nav.xhtml" );
                var caret = chapter.IndexOf( ">Detail<", StringComparison.Ordinal ) + 2;
                var target = ElementAttributes.Describe( "a.xhtml", chapter, caret, caret );
                Check( target.Element == "p" && target.Attributes.SequenceEqual( new ElementAttribute[]
                    {
                        new( "id", "detail" ), new( "class", "body-text" ), new( "title", "Old" )
                    } ),
                    "The selected element's attributes were not described as written" );

                foreach ( var ( desired, message ) in new ( ElementAttribute[], string )[]
                         {
                             ( [ new( "id", "top" ), new( "class", "body-text" ) ], ErrorText.Format( ErrorText.TheIDIsAlreadyUsedInThisDocument, "top" ) ),
                             ( [ new( "id", "two words" ) ], ErrorText.Format( ErrorText.TheIDIsNotValid, "two words" ) ),
                             ( [ new( "class", "body-text" ), new( "title", "Old" ) ], ErrorText.Format( ErrorText.TheIDIsStillReferenced, "detail", 3 ) ),
                             ( [ new( "id", "detail" ), new( "id", "again" ) ], ErrorText.Format( ErrorText.TheAttributeIsListedTwice, "id" ) ),
                             ( [ new( "id", "detail" ), new( "on click", "run()" ) ], ErrorText.Format( ErrorText.TheAttributeIsNotValidXml, "on click" ) )
                         } )
                {
                    var refusal = await AttributeEditRefusal( target, desired );
                    Check( refusal == message, $"Expected the refusal '{message}' but got '{refusal}'" );
                }

                Check( ( await AttributeEditRefusal( target, [ new( "id", "detail" ), new( "onclick", "run()" ) ] ) )?.Contains( "onclick", StringComparison.Ordinal ) == true,
                    "An unpermitted event handler attribute was written" );
                Check( await AttributeEditRefusal( target with
                {
                    Start = target.Start + 1
                }, [ new( "id", "details" ) ] ) == ErrorText.TheElementChangedBeforeItsAttributesWereApplied, "An attribute edit for a changed element was applied" );

                await session.EditElementAttributesAsync( target, [ new( "id", "details" ), new( "class", "body-text first-paragraph" ), new( "lang", "en" ) ] );
                var written = session.Project.After!.GetDocumentSource( "a.xhtml" );
                var linked = session.Project.After!.GetDocumentSource( "nav.xhtml" );
                Check( written.Contains( "<p id='details' class='body-text first-paragraph' lang=\"en\">Detail</p>", StringComparison.Ordinal )
                       && written.Contains( "<p aria-describedby='details'>See <a href='#details'>it</a>.</p>", StringComparison.Ordinal )
                       && linked.Contains( "href=\"a.xhtml#details\"", StringComparison.Ordinal ) && !linked.Contains( "a.xhtml#detail\"", StringComparison.Ordinal ) && session.Dirty,
                    "The attributes and the references to the renamed ID were not written: " + written );
                await session.UndoAsync();
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter && session.Project.After!.GetDocumentSource( "nav.xhtml" ) == navigation, "Undo did not restore both documents" );
                return;

                async Task<string?> AttributeEditRefusal( AttributeTarget attempt, ElementAttribute[] desired )
                {
                    var version = session.ChangeVersion;
                    try
                    {
                        await session.EditElementAttributesAsync( attempt, [ .. desired ] );
                    }
                    catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
                    {
                        Check( session.ChangeVersion == version && session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter && session.Project.After!.GetDocumentSource( "nav.xhtml" ) == navigation,
                            "A refused attribute edit changed the book" );
                        return error.Message;
                    }

                    return null;
                }
            } );
    }
}
