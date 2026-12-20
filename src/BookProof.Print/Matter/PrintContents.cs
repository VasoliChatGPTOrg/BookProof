using System.Text.RegularExpressions;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// One entry of the contents of a print output: its label, its level from 1 and the place it leads to.
/// <paramref name="Fragment"/> is the ID or the element path of the element in the document at <paramref name="Path"/>,
/// or null for the document as a whole.
/// </summary>
public sealed record PrintContentsEntry( string Label, int Level, string Path, string? Fragment );

/// <summary>
/// The contents of a print output (#458), read from an immutable snapshot without changing the book or its navigation
/// document: the entries in reading order and what could not be read as the profile states it.
/// <list type="bullet">
/// <item>An entry is at most one level deeper than the entry before it, and the first is at level 1, so that the
/// entries always nest.</item>
/// <item>Entries with the same label stay separate entries; each leads to its own place.</item>
/// <item>The book's own contents are those of its navigation document or, without entries there, of its NCX (#589).</item>
/// <item>Generated entries fewer than the profile's threshold are joined by the links of the documents (#589),
/// bounded and with the duplicate policy of <see cref="PrintContentsLinks"/>, each at level 1 where it leads in the
/// reading order, so that the printed page numbers never run backwards.</item>
/// <item>When the chosen source gives no entry, the detected chapter starts are listed at level 1 where the profile
/// allows it.</item>
/// <item>A label made from the text of an element is its excerpt, at most
/// <see cref="StructureMatch.ExcerptCharacters"/> characters.</item>
/// </list>
/// </summary>
public sealed record PrintContents( ImmutableArray<PrintContentsEntry> Entries, ImmutableArray<string> Problems )
{
    /// <summary>The longest time the filter expression may take on one label, so that no expression holds up a print.</summary>
    private static readonly TimeSpan FilterTimeLimit = TimeSpan.FromMilliseconds( 250 );

    private static readonly ImmutableArray<string> HeadingXPaths = [ .. HtmlGrammar.Headings.Select( heading => "//" + heading ) ];

    /// <summary>The XPath of every element with an ID, the places a fallback link can lead to inside a document.</summary>
    private const string IdentifiedElements = "//*[@id]";

    private static PrintContents None { get; } = new( [], [] );

    public static PrintContents Read( BookSnapshot book, PrintContentsSettings settings, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( settings );
        if ( !settings.IsUsed )
            return None;

        var problems = ImmutableArray.CreateBuilder<string>();
        var sources = new Lazy<ImmutableArray<StructureSource>>( () => Sources( book ) );
        if ( settings.Source == PrintContentsSource.ExistingNavigation && BookNavigation( book ) is { Count: > 0 } navigation )
            return new( Nested( Filtered( navigation, settings.Filter, problems ) ), problems.ToImmutable() );

        var generated = settings.Source switch
        {
            PrintContentsSource.Headings => Selected( sources.Value, HeadingXPaths, problems, ct ),
            PrintContentsSource.XPathRules => Selected( sources.Value, settings.LevelXPaths, problems, ct ),
            _ => []
        };
        if ( generated.Count == 0 && settings.ListsDetectedChapters )
        {
            generated = Selected( sources.Value, [ settings.ChapterXPath ], problems, ct );
        }

        generated = WithFallbackLinks( book, generated, sources, settings.Links, ct );
        return new( Nested( Filtered( [ .. generated.Select( entry => entry.Entry ) ], settings.Filter, problems ) ), problems.ToImmutable() );
    }

    /// <summary>The generated entries with the fallback links among them when the profile adds links to this many entries (#589).</summary>
    private static List<PlacedEntry> WithFallbackLinks( BookSnapshot book, List<PlacedEntry> generated, Lazy<ImmutableArray<StructureSource>> sources,
        PrintContentsLinks policy, CancellationToken ct )
    {
        if ( !policy.AreAddedTo( generated.Count ) )
            return generated;

        var links = FallbackLinks( generated.Select( entry => entry.Entry ), PrintContentsSources.Links( book, sources.Value, ct ), policy );
        return InReadingOrder( generated, links, sources.Value, ct );
    }

    /// <summary>The book's own contents: those of its EPUB 3 navigation document, or of its EPUB 2 NCX where the navigation document gives none (#589).</summary>
    private static List<PrintContentsEntry> BookNavigation( BookSnapshot book ) => PrintContentsSources.Navigation( book ) is { Count: > 0 } navigation ? navigation : PrintContentsSources.Ncx( book );

    /// <summary>
    /// The links added behind generated entries (#589), in reading order and at most as many as the profile allows: a
    /// link to a place already listed is left out, and so is a link whose label is already listed unless the profile
    /// allows equal labels for distinct places. Entries the source gave are never merged or dropped.
    /// </summary>
    private static PrintContentsEntry[] FallbackLinks( IEnumerable<PrintContentsEntry> generated, IEnumerable<PrintContentsEntry> links, PrintContentsLinks policy )
    {
        var entries = generated.ToArray();
        var places = entries.Select( entry => ( entry.Path, entry.Fragment ) ).ToHashSet();
        var labels = entries.Select( entry => entry.Label ).ToHashSet( StringComparer.Ordinal );
        return
        [
            .. links
                .Where( link => places.Add( ( link.Path, link.Fragment ) ) && ( labels.Add( link.Label ) || policy.AllowsDuplicateLabels ) )
                .Take( policy.MaxLinks )
        ];
    }

    /// <summary>
    /// The generated entries with the fallback links among them where they lead (#589): by the document in the reading order and
    /// the place in its source. A link to a document stands before what the document lists, a link to an element that is
    /// not found after it, and a generated entry before a link to the same place.
    /// </summary>
    private static List<PlacedEntry> InReadingOrder( List<PlacedEntry> generated, PrintContentsEntry[] links, ImmutableArray<StructureSource> sources, CancellationToken ct )
    {
        if ( links.Length == 0 )
            return generated;

        var documents = DocumentIndexes( sources );
        var identified = StructureDetection.Preview( sources, IdentifiedElements, ct ).Matches
            .Where( match => match.Anchor.ElementId is not null )
            .DistinctBy( match => ( match.Anchor.Path, match.Anchor.ElementId ) )
            .ToDictionary( match => ( match.Anchor.Path, match.Anchor.ElementId! ), match => match.SourceOffset );
        var placed = links
            .Where( link => documents.ContainsKey( link.Path ) )
            .Select( link => new PlacedEntry( link, documents[ link.Path ], link.Fragment is null ? - 1 : identified.GetValueOrDefault( ( link.Path, link.Fragment ), int.MaxValue ) ) );
        return [ .. generated
            .Concat( placed )
            .OrderBy( entry => entry.Document )
            .ThenBy( entry => entry.Offset ) ];
    }

    private static Dictionary<string, int> DocumentIndexes( ImmutableArray<StructureSource> sources ) =>
        sources.Select( ( source, index ) => ( source.Path, index ) ).ToDictionary( item => item.Path, item => item.index, StringComparer.Ordinal );

    /// <summary>The content documents in reading order; the layout reports a document it cannot read, and the contents have nothing to list from it.</summary>
    private static ImmutableArray<StructureSource> Sources( BookSnapshot book ) =>
    [
        .. book.ReadingOrder
            .Select( path => book.DecodedResource( path ) is { } text ? new StructureSource( path, text ) : null )
            .OfType<StructureSource>()
    ];

    /// <summary>The elements the expressions select, one level for each expression, in reading order; an element several select takes its first level.</summary>
    private static List<PlacedEntry> Selected( ImmutableArray<StructureSource> sources, ImmutableArray<string> levelXPaths, ImmutableArray<string>.Builder problems, CancellationToken ct )
    {
        List<( int Document, StructureMatch Match, int Level )> selected = [];
        var documents = DocumentIndexes( sources );
        for ( var level = 1; level <= levelXPaths.Length; level ++ )
        {
            try
            {
                var matches = StructureDetection.Preview( sources, levelXPaths[ level - 1 ], ct ).Matches;
                var depth = level;
                selected.AddRange( matches.Select( match => ( documents[ match.Anchor.Path ], match, depth ) ) );
            }
            catch ( InvalidDataException refused )
            {
                problems.Add( refused.Message );
            }
        }

        return [ .. selected
            .Where( item => item.Match.Excerpt.Length > 0 )
            .OrderBy( item => item.Document )
            .ThenBy( item => item.Match.SourceOffset )
            .ThenBy( item => item.Level )
            .DistinctBy( item => ( item.Document, item.Match.SourceOffset ) )
            .Select( item => new PlacedEntry( new( item.Match.Excerpt, item.Level, item.Match.Anchor.Path, item.Match.Anchor.Fragment ), item.Document, item.Match.SourceOffset ) ) ];
    }

    private static List<PrintContentsEntry> Filtered( List<PrintContentsEntry> entries, string filter, ImmutableArray<string>.Builder problems )
    {
        if ( filter.Length == 0 )
            return entries;

        try
        {
            var expression = new Regex( filter, RegexOptions.CultureInvariant, FilterTimeLimit );
            return [ .. entries.Where( entry => !expression.IsMatch( entry.Label ) ) ];
        }
        catch ( Exception refused ) when ( refused is ArgumentException or RegexMatchTimeoutException )
        {
            problems.Add( ErrorText.Format( PrintText.PrintContentsFilterNotValid, filter ) );
            return entries;
        }
    }

    private static ImmutableArray<PrintContentsEntry> Nested( List<PrintContentsEntry> entries )
    {
        var nested = ImmutableArray.CreateBuilder<PrintContentsEntry>( entries.Count );
        var previous = 0;
        foreach ( var entry in entries )
        {
            previous = Math.Clamp( entry.Level, 1, previous + 1 );
            nested.Add( entry with
            {
                Level = previous
            } );
        }

        return nested.MoveToImmutable();
    }

    /// <summary>A generated entry with its place in the reading order: the index of its document and its offset in the document's source.</summary>
    private sealed record PlacedEntry( PrintContentsEntry Entry, int Document, int Offset );
}
