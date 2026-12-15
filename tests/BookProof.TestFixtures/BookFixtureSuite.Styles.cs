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
}
