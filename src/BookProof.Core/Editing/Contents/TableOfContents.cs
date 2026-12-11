using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>
/// One table-of-contents entry: its label, its link target and its depth. <paramref name="Origin"/> is the position the
/// entry had when the table was read, so the entry keeps its original item and link attributes and label markup.
/// </summary>
public sealed record TocEntry( string Label, string Href, int Depth, int? Origin = null );

/// <summary>The table of contents of the EPUB 3 navigation document as read, with the source it was read from.</summary>
public sealed record TocForm( string NavigationPath, string Source, ImmutableArray<TocEntry> Entries );

/// <summary>
/// An entry with the spine position of the document it leads to, whether it comes before the previous entry in
/// reading order, and the problem that keeps it from being applied. A problem the table already had for the same
/// target does not block an unrelated change.
/// </summary>
public sealed record TocRow( TocEntry Entry, int? SpineIndex, bool BeforePreviousInSpine, string? Problem, bool Blocking );

/// <summary>A proposed table of contents and the headings it could not link to, which have no ID.</summary>
public sealed record TocGeneration( ImmutableArray<TocEntry> Entries, ImmutableArray<string> Skipped );

/// <summary>
/// Reads and rewrites the toc list of the EPUB 3 navigation document. Only the list inside the toc nav is rebuilt;
/// the nav's heading and attributes, other navs such as landmarks and page-list, and the rest of the document stay
/// as they are. Every entry must have a label and a link to an existing spine document and fragment, and each level
/// may go at most one step deeper than the entry before it.
/// </summary>
public static partial class TableOfContents
{
    private const string NavigationProperty = "nav";
    private const string TocType = "toc";
    private const string NcxSpineAttribute = "toc";
    private const string IndentUnit = "  ";

    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();


    /// <summary>An entry as it appears in the source: its list item, its link or heading span and its level.</summary>
    private sealed record SourceEntry( SourceElement Item, SourceElement? Link, int Level, string Label, string Href );

    /// <summary>The navigation document named by the package manifest, or null when the book has none.</summary>
    public static string? NavigationPath( Book book )
    {
        if ( !book.IsEpub || book.PackagePath is not { } package )
            return null;
        var item = EpubFormat.PackageChildren( Book.ReadXml( book.Resources[ package ] ), EpubElements.Manifest )
            .FirstOrDefault( entry => NoteSemantics.HasType( ( string? ) entry.Attribute( MarkupAttributes.Properties ), NavigationProperty ) );
        if ( ( string? ) item?.Attribute( MarkupAttributes.Href ) is not { Length: > 0 } href || Book.IsRemote( href ) )
            return null;
        var path = Book.ResolvePath( package, href );
        return book.FindDocument( path ) is null ? null : path;
    }

    /// <summary>
    /// The EPUB 2 NCX the package names (#589): the manifest item the spine's <c>toc</c> attribute names, or else the one
    /// manifest item of the NCX media type; null when the book has none or it is not in the book.
    /// </summary>
    public static string? NcxPath( Book book )
    {
        if ( !book.IsEpub || book.PackagePath is not { } package )
            return null;

        var document = Book.ReadXml( book.Resources[ package ] );
        var manifest = EpubFormat.PackageChildren( document, EpubElements.Manifest ).ToArray();
        var named = ( string? ) document.Descendants().FirstOrDefault( element => element.Name.LocalName == EpubElements.Spine )?.Attribute( NcxSpineAttribute );
        var mediaType = EpubFormat.MediaTypeFor( EpubFormat.NcxExtension );
        var item = manifest.FirstOrDefault( entry => named is not null && ( string? ) entry.Attribute( MarkupAttributes.Id ) == named )
                   ?? manifest.FirstOrDefault( entry => ( string? ) entry.Attribute( MarkupAttributes.MediaType ) == mediaType );
        if ( ( string? ) item?.Attribute( MarkupAttributes.Href ) is not { Length: > 0 } href || Book.IsRemote( href ) )
            return null;

        try
        {
            var path = Book.ResolvePath( package, href );
            return book.Resources.ContainsKey( path ) ? path : null;
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    public static TocForm Read( Book book )
    {
        var path = NavigationPath( book ) ?? throw new InvalidDataException( ErrorText.ThisEPUBHasNoNavigationDocument );
        var source = book.GetDocumentSource( path );
        var ( _, entries ) = Parse( source );
        return new( path, source, [ .. entries.Select( ( entry, index ) => new TocEntry( entry.Label, entry.Href, entry.Level, index ) ) ] );
    }

    /// <summary>The table of contents, or null when the book has no navigation document or that document has no toc list.</summary>
    internal static TocForm? TryRead( Book book )
    {
        if ( NavigationPath( book ) is null )
            return null;
        try
        {
            return Read( book );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    /// <summary>The entries of the toc list in the source of a navigation document, or none when it has no such list.</summary>
    internal static ImmutableArray<TocEntry> ReadEntries( string source )
    {
        if ( NavigationLists.Find( source, TocType ).List is null )
            return [];
        return [ .. Parse( source ).Entries.Select( ( entry, index ) => new TocEntry( entry.Label, entry.Href, entry.Level, index ) ) ];
    }

    /// <summary>Appends a spine document to the EPUB 3 table of contents without rewriting the existing list or other navigation.</summary>
    internal static Task AppendDocumentAsync( Book book, string navigationPath, string documentPath, string label, CancellationToken ct )
    {
        var source = book.GetDocumentSource( navigationPath );
        var list = NavigationLists.Find( source, TocType ).List ?? throw new BookOperationRefusedException( ErrorText.TheNavigationDocumentHasNoTableOfContents );
        var prefix = list.Name[ .. ( list.Name.Length - list.Local.Length ) ];
        var item = prefix + HtmlTags.ListItem;
        var anchor = prefix + HtmlTags.Anchor;
        var href = SecurityElement.Escape( SourceNavigation.Relative( navigationPath, documentPath ) );
        var entry = $"<{item}><{anchor} {MarkupAttributes.Href}=\"{href}\">{SecurityElement.Escape( label )}</{anchor}></{item}>";
        return book.ReplaceDocumentSourceAsync( navigationPath, source.Insert( list.CloseStart, entry ), ct );
    }

    /// <summary>Links an entry can use: every spine document, followed by its headings that have an ID, relative to the navigation document.</summary>
    public static ImmutableArray<string> Targets( Book book, string navigationPath ) => [ .. book.Documents.SelectMany( document =>
    {
        var href = SourceNavigation.Relative( navigationPath, document.Path );
        return document.Dom.QuerySelectorAll( HtmlGrammar.IdentifiedElements )
            .Where( element => HtmlGrammar.Headings.Contains( element.LocalName ) )
            .Select( element => href + "#" + element.Id )
            .Prepend( href );
    } ) ];

    /// <summary>
    /// Proposes entries for the headings of levels 1 to <paramref name="deepestLevel"/> in spine order. An entry that the
    /// table already has for the same link keeps its label and markup, and valid manual entries that no heading produces
    /// stay after the headings of their document. A heading without an ID links to its document when it opens it and is
    /// otherwise listed as skipped, because generating navigation never changes the content documents.
    /// </summary>
    public static TocGeneration Generate( Book book, TocForm current, int deepestLevel )
    {
        var existing = current.Entries.GroupBy( entry => entry.Href, StringComparer.Ordinal ).ToDictionary( group => group.Key, group => group.First(), StringComparer.Ordinal );
        var currentRows = Rows( book, current, current.Entries );
        List<( TocEntry Entry, int Spine, int Level )> generated = [];
        List<string> skipped = [];
        var spine = 0;
        foreach ( var document in book.Documents )
        {
            if ( document.Path == current.NavigationPath )
            {
                spine ++;
                continue;
            }

            var href = SourceNavigation.Relative( current.NavigationPath, document.Path );
            var headings = document.Dom.QuerySelectorAll( string.Join( ",", HtmlGrammar.Headings.Take( Math.Clamp( deepestLevel, 1, HtmlGrammar.Headings.Length ) ) ) );
            var first = true;
            foreach ( var heading in headings )
            {
                var label = Whitespace().Replace( heading.TextContent, " " ).Trim();
                var target = !string.IsNullOrEmpty( heading.Id ) ? href + "#" + heading.Id : first ? href : null;
                first = false;
                if ( target is null || label.Length == 0 )
                {
                    skipped.Add( ErrorText.Format( ErrorText.TableOfContentsHeadingSkipped, document.Path, label ) );
                    continue;
                }

                var level = HtmlGrammar.Headings.IndexOf( heading.LocalName ) + 1;
                var entry = existing.GetValueOrDefault( target ) is { } manual ? manual with
                {
                    Depth = level
                } : new TocEntry( label, target, level );
                generated.Add( ( entry, spine, level ) );
            }

            spine ++;
        }

        var hrefs = generated.Select( item => item.Entry.Href ).ToHashSet( StringComparer.Ordinal );
        var merged = generated.Select( item => ( item.Entry, item.Spine ) ).ToList();
        foreach ( var row in currentRows.Where( row => row.Problem is null && row.SpineIndex is not null && !hrefs.Contains( row.Entry.Href ) ) )
        {
            var after = merged.FindLastIndex( item => item.Spine <= row.SpineIndex );
            merged.Insert( after + 1, ( row.Entry with
            {
                Depth = int.MaxValue
            }, row.SpineIndex!.Value ) );
        }

        var shallowest = generated.Count == 0 ? 1 : generated.Min( item => item.Level );
        List<TocEntry> entries = [];
        foreach ( var ( entry, _ ) in merged )
        {
            var depth = Math.Max( 0, entry.Depth == int.MaxValue ? entries.Count == 0 ? 0 : entries[ ^ 1 ].Depth : entry.Depth - shallowest );
            entries.Add( entry with
            {
                Depth = Math.Min( depth, entries.Count == 0 ? 0 : entries[ ^ 1 ].Depth + 1 )
            } );
        }

        return new( [ .. entries ], [ .. skipped ] );
    }

    /// <summary>Describes <paramref name="entries"/>; problems that <paramref name="original"/> already had for the same target do not block.</summary>
    public static ImmutableArray<TocRow> Rows( Book book, TocForm original, IReadOnlyList<TocEntry> entries )
    {
        var tolerated = Evaluate( book, original.NavigationPath, original.Entries )
            .Where( row => row.Problem is not null )
            .Select( row => ( row.Entry.Href, row.Problem ) )
            .ToHashSet();
        return [ .. Evaluate( book, original.NavigationPath, entries ).Select( row => row with
        {
            Blocking = row.Problem is not null && !tolerated.Contains( ( row.Entry.Href, row.Problem ) )
        } ) ];
    }

    /// <summary>Rebuilds the toc list from <paramref name="form"/> after checking that the navigation document is unchanged and no entry is blocked.</summary>
    internal static async Task ApplyAsync( Book book, TocForm form, CancellationToken ct )
    {
        if ( NavigationPath( book ) != form.NavigationPath || book.GetDocumentSource( form.NavigationPath ) != form.Source )
        {
            throw new BookOperationRefusedException( ErrorText.TheTableOfContentsChangedBeforeItWasApplied );
        }

        var original = Read( book );
        var rows = Rows( book, original, form.Entries );
        var blocked = rows.Select( ( row, index ) => ( Row: row, Index: index ) ).FirstOrDefault( entry => entry.Row.Blocking );
        if ( blocked.Row is { } blockingRow )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TableOfContentsEntryCannotBeApplied, blocked.Index + 1, blockingRow.Entry.Label, blockingRow.Problem ) );
        }

        var ( list, entries ) = Parse( form.Source );
        var markup = Markup( form.Source, list, entries, form.Entries );
        await book.ReplaceDocumentSourceAsync( form.NavigationPath, form.Source[ .. list.OpenEnd ] + markup + form.Source[ list.CloseStart .. ], ct ).ConfigureAwait( false );
    }

    private static IEnumerable<TocRow> Evaluate( Book book, string navigationPath, IReadOnlyList<TocEntry> entries )
    {
        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        int? previous = null;
        for ( var index = 0; index < entries.Count; index ++ )
        {
            var entry = entries[ index ];
            var ( spine, problem ) = Target( book, paths, navigationPath, entry );
            problem = entry.Label.Trim().Length == 0 ? ErrorText.EnterATableOfContentsLabel
                : entry.Depth < 0 || entry.Depth > ( index == 0 ? 0 : entries[ index - 1 ].Depth + 1 ) ? ErrorText.TableOfContentsEntrySkipsALevel
                : problem;
            yield return new( entry, spine, spine < previous, problem, false );
            previous = spine ?? previous;
        }
    }

    private static ( int? Spine, string? Problem ) Target( Book book, IReadOnlySet<string> paths, string navigationPath, TocEntry entry )
    {
        if ( entry.Href.Trim().Length == 0 )
            return ( null, ErrorText.EnterATableOfContentsTarget );
        LocalSourceTarget target;
        try
        {
            target = SourceNavigation.Resolve( paths, navigationPath, entry.Href );
        }
        catch ( InvalidDataException error )
        {
            return ( null, error.Message );
        }

        var spine = book.Documents.Select( document => document.Path ).ToList().IndexOf( target.Path );
        if ( book.FindDocument( target.Path ) is not { } targetDocument )
            return ( null, ErrorText.Format( ErrorText.TableOfContentsTargetIsNotADocument, target.Path ) );
        if ( spine < 0 )
            return ( null, ErrorText.Format( ErrorText.TableOfContentsTargetIsNotInTheSpine, target.Path ) );
        if ( target.Fragment is { } fragment && targetDocument.Dom.GetElementById( fragment ) is null )
            return ( spine + 1, ErrorText.Format( ErrorText.TableOfContentsFragmentIsMissing, fragment, target.Path ) );
        return ( spine + 1, null );
    }

    /// <summary>The toc nav's top-level list and its entries in document order.</summary>
    private static ( SourceElement List, ImmutableArray<SourceEntry> Entries ) Parse( string source )
    {
        var ( elements, _, found ) = NavigationLists.Find( source, TocType );
        var list = found ?? throw new InvalidDataException( ErrorText.TheNavigationDocumentHasNoTableOfContents );
        return ( list, [ .. elements
            .Where( element => element.Local == HtmlTags.ListItem && Inside( element, list ) && ( element.Depth - list.Depth - 1 ) % 2 == 0 )
            .Select( item => Entry( source, elements, list, item ) ) ] );
    }

    private static SourceEntry Entry( string source, SourceElement[] elements, SourceElement list, SourceElement item )
    {
        var link = elements.FirstOrDefault( element => element.Depth == item.Depth + 1 && Inside( element, item ) && element.Local is HtmlTags.Anchor or HtmlTags.Span );
        var label = link is null || link.Empty ? "" : Whitespace().Replace( WebUtility.HtmlDecode( Tags().Replace( source[ link.OpenEnd .. link.CloseStart ], "" ) ), " " ).Trim();
        var href = link?.Attribute( MarkupAttributes.Href, "" ) ?? "";
        return new( item, link, ( item.Depth - list.Depth - 1 ) / 2, label, href );
    }

    private static bool Inside( SourceElement element, SourceElement container ) => NavigationLists.Inside( element, container );

    /// <summary>Nested list items for <paramref name="entries"/>, keeping each original item's attributes and unchanged label markup.</summary>
    private static string Markup( string source, SourceElement list, ImmutableArray<SourceEntry> original, IReadOnlyList<TocEntry> entries )
    {
        var lineStart = source.LastIndexOf( '\n', Math.Max( 0, list.Start - 1 ) ) + 1;
        var indent = string.Concat( source[ lineStart .. list.Start ].TakeWhile( char.IsWhiteSpace ) );
        var markup = new StringBuilder();
        var current = - 1;
        foreach ( var entry in entries )
        {
            // A level that an existing table already skipped is written one level deeper, so the list stays well formed.
            var depth = Math.Clamp( entry.Depth, 0, current + 1 );
            switch ( current )
            {
                case >= 0 when depth > current:
                    markup.Append( Line( current ) ).Append( IndentUnit ).Append( '<' ).Append( HtmlTags.OrderedList ).Append( '>' );
                    break;

                case >= 0:
                    markup.Append( "</" ).Append( HtmlTags.ListItem ).Append( '>' );
                    for ( ; current > depth; current -- )
                    {
                        markup.Append( "</" ).Append( HtmlTags.OrderedList ).Append( "></" ).Append( HtmlTags.ListItem ).Append( '>' );
                    }

                    break;
            }

            markup.Append( Line( depth ) ).Append( ItemMarkup( source, entry, entry.Origin is { } origin && origin < original.Length ? original[ origin ] : null ) );
            current = depth;
        }

        if ( current >= 0 )
        {
            markup.Append( "</" ).Append( HtmlTags.ListItem ).Append( '>' );
        }

        for ( ; current > 0; current -- )
        {
            markup.Append( "</" ).Append( HtmlTags.OrderedList ).Append( "></" ).Append( HtmlTags.ListItem ).Append( '>' );
        }

        return markup.Append( '\n' ).Append( indent ).ToString();
        string Line( int level ) => "\n" + indent + IndentUnit + string.Concat( Enumerable.Repeat( IndentUnit + IndentUnit, level ) );
    }

    /// <summary>An open list item with its link or heading span; the caller closes the item after any nested list.</summary>
    private static string ItemMarkup( string source, TocEntry entry, SourceEntry? original )
    {
        var item = original is null || original.Item.Empty ? "<" + HtmlTags.ListItem + ">" : source[ original.Item.Start .. original.Item.OpenEnd ];
        var linked = entry.Href.Trim().Length > 0;
        var tag = linked ? HtmlTags.Anchor : HtmlTags.Span;
        var attributes = string.Concat( ( original?.Link?.Attributes ?? [] )
            .Where( attribute => attribute.Local != MarkupAttributes.Href )
            .Select( attribute => $" {attribute.Name}=\"{SecurityElement.Escape( attribute.Value )}\"" ) );
        if ( linked )
        {
            attributes += $" {MarkupAttributes.Href}=\"{SecurityElement.Escape( entry.Href.Trim() )}\"";
        }

        var label = original is { Link: { Empty: false } link } && original.Label == entry.Label ? source[ link.OpenEnd .. link.CloseStart ] : SecurityElement.Escape( entry.Label.Trim() );
        return $"{item}<{tag}{attributes}>{label}</{tag}>";
    }
}
