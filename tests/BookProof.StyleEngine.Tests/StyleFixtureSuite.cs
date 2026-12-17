using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.StyleEngine.Tests;

public abstract class StyleFixtureSuite : BookFixtureSuite
{
    static StyleFixtureSuite() => ManagedStyles.Register();
    /// <summary>The computed value of a property on the first element the selector finds.</summary>
    protected static string? DirectValue( Book book, string selector, string property, string path = "a.xhtml" )
    {
        using var model = new DesignDocument( book.GetDocumentSource( path ), book, path );
        var target = model.Body!.QuerySelector( selector )!;
        return DesignDocument.ComputedValue( target, property );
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

    /// <summary>A current selection of one paragraph of the fixture's first chapter.</summary>
    protected static ParagraphSelection PromotionParagraph( EditingSession session, int index = 0 )
    {
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        return new( buffer.Side, buffer.Path, index, buffer.Revision );
    }
}
