using System.Security;
using System.Xml.Linq;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>Divides and joins the documents of the spine and moves blocks between them (#463).</summary>
public static partial class BookFiles
{
    private const char Epub2 = '2';

    /// <summary>The document <paramref name="offset"/> places further in reading order; null when there is none.</summary>
    public static string? Neighbor( Book book, string path, int offset )
    {
        var index = book.Documents.Select( document => document.Path ).ToList().IndexOf( path );
        return index < 0 ? null : book.Documents.ElementAtOrDefault( index + offset )?.Path;
    }

    /// <summary>
    /// Splits a spine document at a boundary between its blocks into a new document named <paramref name="name"/> placed after it. The new
    /// document keeps the head, the attributes of the body and the section around the whole content. Links follow what they lead to.
    /// </summary>
    internal static ResourceMove Split( Book book, string path, string expectedSource, int offset, string name )
    {
        var package = Package( book );
        var content = Chapter( book, package, path, expectedSource );
        if ( !name.EndsWith( DocumentExtension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( EpubNavigationErrors.ANewDocumentMustBeXhtml );
        }

        var target = NewPath( book, Folder( path ), name );
        ContentPart moved = new( path, SectionBoundary( content, offset ), content.Source.Length );
        ContentMove move = new( book,
            package,
            [
                new( path, new( path, 0, moved.Start ), moved with
                {
                    Start = content.Holder.CloseStart
                } ),
                new( target, new( path, 0, content.Holder.OpenEnd ), moved )
            ],
            null,
            [] );
        AddToSpine( book, package, target, path );
        return move.Write( moved );
    }

    /// <summary>
    /// Adds the content of the next document in reading order to the end of <paramref name="path"/> and removes the file it came from. The
    /// content gets a section with the attributes of its body and its language when they differ from those it comes to.
    /// </summary>
    internal static ResourceMove Merge( Book book, string path )
    {
        var package = Package( book );
        var first = Chapter( book, package, path );
        var second = Chapter( book, package, RequireNeighbor( book, path, 1 ) );
        RequireSameSurroundings( book, package, second, first );
        var body = second.Body;
        var at = first.BlankBefore( first.Body.CloseStart );
        var gap = first.Source[ at .. first.Body.CloseStart ];
        var language = InheritedLanguage( body, first.Body );
        if ( language.Length == 0 && ( body.AttributeCount == 0 || AttributesOf( body ).SetEquals( AttributesOf( first.Body ) ) ) )
            return Join( new( second.Path, second.BlankAfter( body.OpenEnd ), body.CloseStart ), gap, "" );

        var section = ( ( string? ) package.Root!.Attribute( MarkupAttributes.Version ) )?.StartsWith( Epub2 ) == true ? HtmlTags.Div : HtmlTags.Section;
        return Join( new( second.Path, NameEnd( body ), body.CloseStart ), $"{gap}<{section}", $"</{section}>{gap}" );

        ResourceMove Join( ContentPart moved, string before, string after ) => new ContentMove( book,
            package,
            [ new( path,
                new( path, 0, at ),
                ContentPart.New( before ),
                moved,
                ContentPart.New( after ),
                new( path, first.Body.CloseStart, first.Source.Length ) ) ],
            second.Path,
            language.Length == 0 ? [] : [ ( second.Path, NameEnd( body ), language ) ] ).Write( moved );

        static HashSet<( string, string )> AttributesOf( SourceElement element ) => [ .. element.Attributes.Select( attribute => ( attribute.Name, attribute.Value ) ) ];
    }

    /// <summary>
    /// Moves the blocks that a selection touches to the neighbor in reading order: to the end of the document before
    /// <paramref name="path"/> when <paramref name="direction"/> is negative, to the start of the one after it otherwise.
    /// </summary>
    internal static ResourceMove MoveBlocks( Book book, string path, string expectedSource, int anchor, int active, int direction )
    {
        var package = Package( book );
        var from = Chapter( book, package, path, expectedSource );
        var to = Chapter( book, package, RequireNeighbor( book, path, Math.Sign( direction ) ) );
        var blocks = from.BlocksAt( anchor, active );
        if ( blocks.IsEmpty )
        {
            throw new InvalidDataException( EpubNavigationErrors.SelectTheBlocksToMove );
        }

        if ( blocks.Length == from.Blocks.Length )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentNeedsABlock, path ) );
        }

        RequireSameSurroundings( book, package, from, to );
        var ( at, blankEnd ) = direction < 0
            ? ( to.BlankBefore( to.Holder.CloseStart ), to.Holder.CloseStart )
            : ( to.Holder.OpenEnd, to.BlankAfter( to.Holder.OpenEnd ) );
        ContentPart moved = new( path, blocks[ 0 ].Start, blocks[ ^ 1 ].End );
        return new ContentMove( book,
            package,
            [
                new( path, new( path, 0, from.BlankBefore( moved.Start ) ), new( path, moved.End, from.Source.Length ) ),
                new( to.Path,
                    new( to.Path, 0, at ),
                    ContentPart.New( to.Source[ at .. blankEnd ] ),
                    moved,
                    new( to.Path, at, to.Source.Length ) )
            ],
            null,
            blocks
                .Select( block => ( path, NameEnd( block ), Language: InheritedLanguage( block, to.Holder ) ) )
                .Where( addition => addition.Language.Length > 0 ) ).Write( moved );
    }

    private static int NameEnd( SourceElement element ) => element.NameStart + element.Name.Length;

    private static string LanguageAttributes( string tag ) => $" {MarkupAttributes.XmlLang}=\"{SecurityElement.Escape( tag )}\" {MarkupAttributes.Lang}=\"{SecurityElement.Escape( tag )}\"";

    /// <summary>The language that an element inherits where it stands and would not inherit in <paramref name="home"/>, as attributes.</summary>
    private static string InheritedLanguage( SourceElement element, SourceElement home ) =>
        element is { Language: null, XmlLanguage: null, Inherited: { } language } && language != home.Effective ? LanguageAttributes( language ) : "";

    /// <summary>The content of a spine document; <paramref name="expectedSource"/> is the text that the offsets of the operation were read in.</summary>
    private static ChapterContent Chapter( Book book, XDocument package, string path, string? expectedSource = null )
    {
        RequireChangeable( book, path );
        _ = SpineEntry( book, package, path ) ?? throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentIsNotInTheSpine, path ) );
        var content = ChapterContent.Read( book, path );
        return expectedSource is null || content.Source == expectedSource
            ? content
            : throw new BookOperationRefusedException( EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied );
    }

    private static string RequireNeighbor( Book book, string path, int offset ) => Neighbor( book, path, offset )
        ?? throw new InvalidDataException( ErrorText.Format( offset < 0 ? EpubNavigationErrors.TheDocumentIsTheFirst : EpubNavigationErrors.TheDocumentIsTheLast, path ) );

    /// <summary>
    /// Refuses content that would look or work differently in another document, because that one does not have its stylesheets, style
    /// elements, scripts or media overlay. The navigation document neither gives nor takes content.
    /// </summary>
    private static void RequireSameSurroundings( Book book, XDocument package, ChapterContent from, ChapterContent to )
    {
        if ( EpubNavigationFiles.NavigationPath( book ) is { } navigation && ( navigation == from.Path || navigation == to.Path ) )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheNavigationDocumentCannotBeRemoved, navigation ) );
        }

        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        if ( Head( from ).ExceptBy( Head( to ).Select( item => item.Key ), item => item.Key ).FirstOrDefault() is { Name: { } name } )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentLacksWhatTheContentUses, to.Path, name, from.Path ) );
        }

        if ( Overlay( from ) is { } overlay && overlay != Overlay( to ) )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentHasAMediaOverlay, from.Path ) );
        }

        return;

        IEnumerable<( string Key, string Name )> Head( ChapterContent content ) => content.Elements
            .TakeWhile( element => element.Start < content.Body.Start )
            .Where( element => element.Local is HtmlTags.Style or HtmlTags.Script || element.Local == HtmlTags.Link && NoteSemantics.HasType( element.Attribute( MarkupAttributes.Rel, "" ), StylesheetRelation ) )
            .Select( element => ( element.Attribute( MarkupAttributes.Href, "" ) ?? element.Attribute( MarkupAttributes.Src, "" ) ) is { } target
                ? Resolve( paths, content.Path, target )?.Target is { } known ? ( known, known ) : ( target, target )
                : ( content.Source[ element.OpenEnd .. element.CloseStart ].Trim(), $"<{element.Local}>" ) );

        string? Overlay( ChapterContent content ) => ManifestItems( book, package, content.Path )
            .Select( item => ( string? ) item.Attribute( MarkupAttributes.MediaOverlay ) )
            .FirstOrDefault( value => value is not null );
    }

    /// <summary>The split offset for a caret between the blocks of a document, or at the start or end of one; refuses anything else.</summary>
    private static int SectionBoundary( ChapterContent content, int offset )
    {
        var block = content.Blocks.FirstOrDefault( block => block.Start < offset && offset < block.End );
        int? split = block switch
        {
            null => offset,
            { Empty: false } when offset == block.OpenEnd => block.Start,
            { Empty: false } when offset == block.CloseStart => block.End,
            _ => null
        };
        return split is { } boundary && boundary >= content.Holder.OpenEnd && boundary <= content.Holder.CloseStart &&
            content.Blocks.Any( before => before.End <= boundary ) && content.Blocks.Any( after => after.Start >= boundary )
                ? boundary
                : throw new InvalidDataException( EpubNavigationErrors.SectionBreaksBelongBetweenTopLevelBlocks );
    }
}
