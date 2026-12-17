using Vipl.BookProof.EpubNavigation.Localization;
using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>One page-list entry: the printed page label and its link to a page marker.</summary>
public sealed record PageListEntry( string Label, string Href );

/// <summary>The page-list nav of the navigation document as read; <paramref name="Exists"/> is false when the document has none.</summary>
public sealed record PageListForm( string NavigationPath, string Source, bool Exists, ImmutableArray<PageListEntry> Entries );

/// <summary>An entry with the problem that keeps the list from being applied.</summary>
public sealed record PageListRow( PageListEntry Entry, string? Problem );

/// <summary>
/// Reads, proposes and rewrites the page-list nav of the EPUB 3 navigation document. Every entry must name a printed page once and
/// link once to a page marker in a spine document. The toc nav, other navs and the spine are never changed.
/// </summary>
public static partial class PageList
{
    private const string PageListType = "page-list";
    private const string TocNavigationType = "toc";
    private const string IndentUnit = "  ";

    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();

    public static PageListForm Read( Book book )
    {
        var path = EpubNavigationFiles.NavigationPath( book ) ?? throw new InvalidDataException( EpubNavigationErrors.ThisEPUBHasNoNavigationDocument );
        var source = book.GetDocumentSource( path );
        var ( nav, _, items ) = Parse( source );
        return new( path, source, nav is not null, [ .. items.Select( item => Entry( source, item ) ) ] );
    }

    /// <summary>One entry for each page marker with an ID, in reading order, labelled by its title, accessible name or text.</summary>
    public static ImmutableArray<PageListEntry> Markers( Book book, string navigationPath ) => [ .. book.Documents
        .Where( document => document.Path != navigationPath )
        .SelectMany( document => document.Dom.QuerySelectorAll( HtmlGrammar.IdentifiedElements )
            .Where( element => PageSemantics.IsMarker( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) ) )
            .Select( element => new PageListEntry( Clean( element.GetAttribute( MarkupAttributes.Title ) ?? element.GetAttribute( MarkupAttributes.AriaLabel ) ?? element.TextContent ),
                SourceNavigation.Relative( navigationPath, document.Path ) + "#" + element.Id ) ) ) ];

    /// <summary>Each entry with its problem: no label, a repeated label or target, or a link that is not a page marker in a spine document.</summary>
    public static ImmutableArray<PageListRow> Rows( Book book, string navigationPath, IReadOnlyList<PageListEntry> entries )
    {
        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        var labels = RepeatedKeys.Of( entries, entry => entry.Label );
        var targets = RepeatedKeys.Of( entries, entry => entry.Href );
        return [ .. entries.Select( entry => new PageListRow( entry,
            entry.Label.Trim().Length == 0 ? EpubNavigationErrors.EnterAPageListLabel
            : labels.Contains( entry.Label.Trim() ) ? ErrorText.Format( EpubNavigationErrors.PageListLabelRepeated, entry.Label.Trim() )
            : targets.Contains( entry.Href.Trim() ) ? ErrorText.Format( EpubNavigationErrors.PageListTargetRepeated, entry.Href.Trim() )
            : TargetProblem( book, paths, navigationPath, entry.Href ) ) ) ];
    }

    /// <summary>Writes the entries into the page-list nav, creating it after the toc nav or removing it when no entry remains.</summary>
    internal static async Task ApplyAsync( Book book, PageListForm form, IReadOnlyList<PageListEntry> entries, CancellationToken ct )
    {
        if ( EpubNavigationFiles.NavigationPath( book ) != form.NavigationPath || book.GetDocumentSource( form.NavigationPath ) != form.Source )
        {
            throw new BookOperationRefusedException( EpubNavigationErrors.ThePageListChangedBeforeItWasApplied );
        }

        if ( Rows( book, form.NavigationPath, entries ).FirstOrDefault( row => row.Problem is not null ) is { } blocked )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.PageListEntryCannotBeApplied, blocked.Entry.Label, blocked.Problem ) );
        }

        if ( WithEntries( form.Source, entries ) is not { } updated )
            return;

        await book.ReplaceDocumentSourceAsync( form.NavigationPath, updated, ct ).ConfigureAwait( false );
    }

    /// <summary>
    /// The navigation document with the entries as its page-list nav: created after the toc nav, refilled, or removed when no entry
    /// remains; null when there is no nav and no entry. The entries are not checked against a book here.
    /// </summary>
    internal static string? WithEntries( string source, IReadOnlyList<PageListEntry> entries )
    {
        var ( nav, list, _ ) = Parse( source );
        string updated;
        if ( nav is null )
        {
            if ( entries.Count == 0 )
                return null;
            var toc = NavigationLists.Find( source, TocNavigationType ).Nav ?? throw new InvalidDataException( EpubNavigationErrors.TheNavigationDocumentHasNoTableOfContents );
            var markup = $"\n<nav epub:type=\"{PageListType}\" {MarkupAttributes.Hidden}=\"{MarkupAttributes.Hidden}\"><ol>{Items( entries, "\n" + IndentUnit )}\n</ol></nav>";
            updated = source[ .. toc.End ] + markup + source[ toc.End .. ];
        }
        else if ( entries.Count == 0 )
        {
            updated = source[ .. nav.Start ] + source[ nav.End .. ];
        }
        else
        {
            var target = list ?? throw new InvalidDataException( EpubNavigationErrors.ThePageListHasNoList );
            updated = source[ .. target.OpenEnd ] + Items( entries, "\n" + IndentUnit ) + "\n" + source[ target.CloseStart .. ];
        }

        SourceText.ValidateXhtml( updated );
        return updated;
    }

    /// <summary>Whether the navigation document already has a page-list nav.</summary>
    internal static bool Exists( string source ) => Parse( source ).Nav is not null;

    private static string Items( IReadOnlyList<PageListEntry> entries, string indent )
    {
        var markup = new StringBuilder();
        foreach ( var entry in entries )
        {
            markup.Append( indent ).Append( "<li><a href=\"" ).Append( SecurityElement.Escape( entry.Href.Trim() ) ).Append( "\">" )
                .Append( SecurityElement.Escape( entry.Label.Trim() ) ).Append( "</a></li>" );
        }

        return markup.ToString();
    }

    private static string? TargetProblem( Book book, IReadOnlySet<string> paths, string navigationPath, string href )
    {
        LocalSourceTarget target;
        try
        {
            target = SourceNavigation.Resolve( paths, navigationPath, href.Trim() );
        }
        catch ( InvalidDataException error )
        {
            return error.Message;
        }

        if ( book.FindDocument( target.Path ) is not { } document || book.Documents.All( item => item.Path != target.Path ) )
            return ErrorText.Format( EpubNavigationErrors.TableOfContentsTargetIsNotInTheSpine, target.Path );
        if ( target.Fragment is not { } fragment || document.Dom.GetElementById( fragment ) is not { } element )
            return ErrorText.Format( EpubNavigationErrors.TableOfContentsFragmentIsMissing, target.Fragment ?? "", target.Path );
        return PageSemantics.IsMarker( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) )
            ? null
            : ErrorText.Format( EpubNavigationErrors.PageListTargetIsNotAPageMarker, fragment, target.Path );
    }

    /// <summary>The page-list nav, its list and the list's entry items in document order.</summary>
    private static ( SourceElement? Nav, SourceElement? List, SourceElement[] Items ) Parse( string source )
    {
        var ( elements, nav, list ) = NavigationLists.Find( source, PageListType );
        if ( nav is null || list is null )
            return ( nav, null, [] );
        return ( nav, list, [ .. elements
            .Where( element => element.Local == HtmlTags.Anchor && element.Depth == list.Depth + 2 && NavigationLists.Inside( element, list ) ) ] );
    }

    private static PageListEntry Entry( string source, SourceElement link ) => new( link.Empty ? "" : Clean( WebUtility.HtmlDecode( Tags().Replace( source[ link.OpenEnd .. link.CloseStart ], "" ) ) ),
        link.Attribute( MarkupAttributes.Href, "" ) ?? "" );

    private static string Clean( string text ) => Whitespace().Replace( text, " " ).Trim();
}
