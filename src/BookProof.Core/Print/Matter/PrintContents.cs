using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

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

    public static PrintContents None { get; } = new( [], [] );

    public static PrintContents Read( BookSnapshot book, PrintContentsSettings settings, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( settings );
        if ( !settings.IsUsed )
            return None;

        var problems = ImmutableArray.CreateBuilder<string>();
        var sources = new Lazy<ImmutableArray<StructureSource>>( () => Sources( book ) );
        var entries = settings.Source switch
        {
            PrintContentsSource.Headings => Selected( sources.Value, HeadingXPaths, problems, ct ),
            PrintContentsSource.XPathRules => Selected( sources.Value, settings.LevelXPaths, problems, ct ),
            _ => Navigation( book )
        };
        if ( entries.Count == 0 && settings.ListsDetectedChapters )
        {
            entries = Selected( sources.Value, [ settings.ChapterXPath ], problems, ct );
        }

        return new( Nested( Filtered( entries, settings.Filter, problems ) ), problems.ToImmutable() );
    }

    private static ImmutableArray<StructureSource> Sources( BookSnapshot book )
    {
        var sources = ImmutableArray.CreateBuilder<StructureSource>();
        foreach ( var path in book.ReadingOrder )
        {
            try
            {
                if ( book.TryGetResource( path, out var bytes ) )
                {
                    sources.Add( new( path, Book.Decode( bytes ) ) );
                }
            }
            catch ( System.Text.DecoderFallbackException )
            {
                // The layout reports a document it cannot read; the contents have nothing to list from it.
            }
        }

        return sources.ToImmutable();
    }

    /// <summary>The entries of the book's navigation document that lead somewhere, with their targets as book paths.</summary>
    private static List<PrintContentsEntry> Navigation( BookSnapshot book )
    {
        List<PrintContentsEntry> entries = [];
        if ( book.NavigationPath is not { } navigation || !book.TryGetResource( navigation, out var bytes ) )
            return entries;

        string source;
        try
        {
            source = Book.Decode( bytes );
        }
        catch ( System.Text.DecoderFallbackException )
        {
            return entries;
        }

        foreach ( var entry in TableOfContents.ReadEntries( source ) )
        {
            if ( entry.Label.Length == 0 || entry.Href.Length == 0 || Book.IsRemote( entry.Href ) )
                continue;

            string path;
            try
            {
                path = Book.ResolvePath( navigation, entry.Href );
            }
            catch ( InvalidDataException )
            {
                continue;
            }

            var fragment = entry.Href.Split( '#', 2 ) is [ _, { Length: > 0 } stated ] ? stated : null;
            entries.Add( new( entry.Label, entry.Depth + 1, path, fragment ) );
        }

        return entries;
    }

    /// <summary>The elements the expressions select, one level for each expression, in reading order; an element several select takes its first level.</summary>
    private static List<PrintContentsEntry> Selected( ImmutableArray<StructureSource> sources, ImmutableArray<string> levelXPaths, ImmutableArray<string>.Builder problems, CancellationToken ct )
    {
        List<( int Document, StructureMatch Match, int Level )> selected = [];
        var documents = sources.Select( ( source, index ) => ( source.Path, index ) ).ToDictionary( item => item.Path, item => item.index, StringComparer.Ordinal );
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
            .Select( item => new PrintContentsEntry( item.Match.Excerpt, item.Level, item.Match.Anchor.Path, item.Match.Anchor.Fragment ) ) ];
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
            problems.Add( ErrorText.Format( ErrorText.PrintContentsFilterNotValid, filter ) );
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
}
