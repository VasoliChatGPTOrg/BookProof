using System.Xml.Linq;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Markup;

namespace Vipl.BookProof.TestFixtures;

public abstract partial class BookFixtureSuite
{
    /// <summary>A session on a two-chapter revision that already has the managed named-styles stylesheet, with the same book as the original.</summary>
    protected static async Task<EditingSession> DirectFixture( string? body = null, string css = "", ( string Path, string Body )[]? additional = null )
    {
        var book = await ChapterBook( [
            ( "a.xhtml", body ?? "<p id='one' class='bp-body'>Alpha <strong id='meaning'>word</strong> tail.</p><p id='two' class='bp-body'>Other paragraph.</p>" ),
            ( "b.xhtml", "<p id='three' class='bp-body'>Other file.</p>" ), .. additional ?? [] ] );
        if ( css.Length > 0 )
        {
            await book.ReplaceDocumentSourceAsync( "a.xhtml", book.GetDocumentSource( "a.xhtml" ).Replace( "</head>", "<style>" + css + "</style></head>", StringComparison.Ordinal ) );
        }

        var setup = new EditingSession( new ReviewProject
        {
            After = book
        } );
        await setup.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ) ) );
        var ready = await Book.LoadBytesAsync( "direct.epub", await setup.Project.After!.ExportBytesAsync() );
        return new( new ReviewProject
        {
            Before = ready,
            After = ready
        } );
    }

    /// <summary>The bytes of every resource as the exported book carries them.</summary>
    protected static async Task<Dictionary<string, byte[]>> HistoryResourcesAsync( Book book )
    {
        var exported = await Book.LoadBytesAsync( "history.epub", await book.ExportBytesAsync() );
        return exported.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
    }

    protected static async Task<bool> HistoryMatchesAsync( Book book, Dictionary<string, byte[]> expected )
    {
        var actual = await HistoryResourcesAsync( book );
        return actual.Count == expected.Count && expected.All( pair => actual.TryGetValue( pair.Key, out var bytes ) && bytes.SequenceEqual( pair.Value ) );
    }

    /// <summary>Checks that the operation is refused and leaves the book, its bytes and the history as they were.</summary>
    protected static async Task BookStyleRefusedAsync( EditingSession session, Func<Task> operation )
    {
        var book = session.Project.After!;
        var bytes = await HistoryResourcesAsync( book );
        var undo = session.CanUndo;
        var refused = false;
        try
        {
            await operation();
        }
        catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
        {
            refused = true;
        }
        Check( refused && ReferenceEquals( book, session.Project.After ) && session.CanUndo == undo
            && await HistoryMatchesAsync( book, bytes ), "A refused style operation changed the book or history" );
    }

    /// <summary>The direct formatting fixture with a monospace font on its marked word.</summary>
    protected static async Task<EditingSession> DirectFontFixture( string? body = null, string css = "" )
    {
        var session = await DirectFixture( body, css );
        await session.ApplyCharacterStyleAsync( DirectTarget( session ), CssProperties.FontFamily, CssFontFamilies.Monospace );
        return session;
    }

    /// <summary>The source range of a word that ends an inline element of the fixture.</summary>
    protected static CharacterTarget DirectTarget( EditingSession session, string path = "a.xhtml", string text = "word" )
    {
        var source = session.Project.After!.GetDocumentSource( path );
        var start = source.IndexOf( text + "<", StringComparison.Ordinal );
        return new( path, source, start, start + text.Length );
    }

    /// <summary>The stylesheet that holds the book's direct formatting.</summary>
    protected static string DirectSheet( Book book ) => book.StylesheetPaths.Single( path =>
        Book.Decode( book.Resources[ path ] ).StartsWith( "/* BookProof direct formatting v1\n", StringComparison.Ordinal ) );

    /// <summary>The computed value of a property on the first element the selector finds.</summary>
    protected static string? DirectValue( Book book, string selector, string property, string path = "a.xhtml" )
    {
        using var model = new DesignDocument( book.GetDocumentSource( path ), book, path );
        var target = model.Body!.QuerySelector( selector )!;
        return DesignDocument.ComputedValue( target, property );
    }

    /// <summary>A current selection of one paragraph of the fixture's first chapter.</summary>
    protected static ParagraphSelection PromotionParagraph( EditingSession session, int index = 0 )
    {
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        return new( buffer.Side, buffer.Path, index, buffer.Revision );
    }

    /// <summary>The author stylesheet of the stylesheet fixture.</summary>
    protected const string CssSheet = "styles/book.css";

    /// <summary>A chapter of the stylesheet fixture, which links the author stylesheet.</summary>
    protected static string CssPage( string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>t</title><link rel='stylesheet' href='{CssSheet}'/></head><body>\n{body}\n</body></html>";

    /// <summary>A session whose Revision holds two chapters that link one stylesheet with a class rule and an important rule.</summary>
    protected static async Task<EditingSession> CssSession()
    {
        return new( new ReviewProject
        {
            Before = await Styled( ( "a.xhtml", "<p class='note'>Alpha</p>" ) ),
            After = await Styled( ( "a.xhtml", "<p class='note'>Alpha</p>" ), ( "b.xhtml", "<p class='note fixed'>Beta</p>" ) )
        } );

        static Task<Book> Styled( params ( string Path, string Body )[] chapters )
        {
            var items = chapters.Select( ( chapter, index ) => $"<item id='c{index}' href='{chapter.Path}' media-type='application/xhtml+xml'/>" );
            var order = chapters.Select( ( _, index ) => $"<itemref idref='c{index}'/>" );
            var files = chapters.ToDictionary( chapter => chapter.Path, chapter => CssPage( chapter.Body ) );
            files[ CssSheet ] = "p.note { text-align: justify; } .fixed { text-align: end !important; }";
            files[ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='css' href='{CssSheet}' media-type='text/css'/>{string.Concat( items )}</manifest><spine>{string.Concat( order )}</spine></package>";
            return EpubBook( "css.epub", "package.opf", files );
        }
    }

    /// <summary>Checks that one Undo restores the whole preceding book and Redo brings the requested font back.</summary>
    protected static async Task StyleHistoryRoundtripAsync( EditingSession session, Dictionary<string, byte[]> before, string selector, bool onlyEdit = false )
    {
        await session.UndoAsync();
        Check( await HistoryMatchesAsync( session.Project.After!, before ) && ( !onlyEdit || !session.CanUndo ), "One Undo did not restore the complete preceding book" );
        await session.RedoAsync();
        CheckDirectValue( session.Project.After!, selector, CssProperties.FontFamily, CssFontFamilies.Monospace, "Redo lost the requested font" );
    }

    /// <summary>Checks the computed value of a property on the first element the selector finds.</summary>
    protected static void CheckDirectValue( Book book, string selector, string property, string expected, string message )
        => Check( DirectValue( book, selector, property ) == expected, message );

    /// <summary>The element of a parsed document that carries the given ID.</summary>
    protected static XElement ListElement( XContainer xml, string id ) => xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == id );
}
