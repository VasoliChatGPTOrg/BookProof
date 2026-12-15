using System.Globalization;
using System.Text;
using System.Xml;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// What the heuristics know about the whole book: which IDs links and ID references target, how often each word and hyphenated
/// form occurs, the median block length that line lengths are compared with, and how often each plain-text italic marker
/// forms a pair.
/// </summary>
internal sealed class HeuristicBookContext
{
    /// <summary>Fewer blocks than this give no meaningful median line length.</summary>
    private const int MinimumLengthSample = 5;

    private readonly HashSet<( string Path, string Id )> _targets = [];
    private readonly Dictionary<string, int> _words = new( StringComparer.Ordinal );
    private readonly Dictionary<string, double> _medians = new( StringComparer.Ordinal );
    private readonly Dictionary<char, int> _italicMarkers = [];

    /// <summary>A base URI or an unreadable document hides where some links point, so every ID counts as a target.</summary>
    private bool _targetsUnknown;

    private double? _bookMedian;

    internal OcrHeuristicOptions Options { get; }

    private HeuristicBookContext( OcrHeuristicOptions options ) => Options = options;

    internal static HeuristicBookContext Collect( OcrHeuristicOptions options, IReadOnlyList<HeuristicDocumentModel> documents, IReadOnlyList<HeuristicDocument> linkSources,
        bool unreadableDocuments, CancellationToken ct )
    {
        var context = new HeuristicBookContext( options )
        {
            _targetsUnknown = unreadableDocuments
        };
        var paths = documents
            .Select( document => document.Path )
            .Concat( linkSources.Select( source => source.Path ) )
            .ToImmutableHashSet( StringComparer.Ordinal );
        foreach ( var document in documents )
        {
            ct.ThrowIfCancellationRequested();
            context.AddReferences( paths, document.Path, document.Elements, document.DeclaresBase );
            context.AddWords( document );
            context.AddMedian( document );
            if ( options.Italicize )
            {
                context.AddItalicMarkers( document );
            }
        }

        foreach ( var source in linkSources )
        {
            context.AddReferences( paths, source, ct );
        }

        context._bookMedian = Median( documents.SelectMany( LineLengths ) );
        return context;
    }

    /// <summary>Whether a link, a note reference, the navigation or an ID reference may point at this ID.</summary>
    internal bool Targets( string path, string? id ) => !string.IsNullOrEmpty( id ) && ( _targetsUnknown || _targets.Contains( ( path, id ) ) );

    /// <summary>How often a word or hyphenated form occurs in the book's text, ignoring case.</summary>
    internal int Occurrences( string word ) => _words.GetValueOrDefault( NormalizeWord( word ) );

    /// <summary>How many marked italic phrases the book writes with this marker.</summary>
    internal int ItalicMarkerUses( char marker ) => _italicMarkers.GetValueOrDefault( marker );

    private void AddItalicMarkers( HeuristicDocumentModel document )
    {
        foreach ( var marker in ItalicPatternHeuristic.Markers( document ) )
        {
            _italicMarkers[ marker ] = _italicMarkers.GetValueOrDefault( marker ) + 1;
        }
    }

    /// <summary>The median length of the document's paragraphs, or of the book's when the document has too few, or none at all.</summary>
    internal double? ReferenceLength( string path ) => _medians.TryGetValue( path, out var median ) ? median : _bookMedian;

    /// <summary>A word as the lexicon counts it: composed, lower case, with one hyphen and one apostrophe character.</summary>
    private static string NormalizeWord( string word )
    {
        var normalized = new StringBuilder( word.Length );
        foreach ( var character in word.Normalize( NormalizationForm.FormC ).Where( character => char.GetUnicodeCategory( character ) != UnicodeCategory.Format ) )
        {
            normalized.Append( character switch
            {
                _ when HeuristicWords.IsHyphen( character ) => '-',
                _ when HeuristicWords.IsApostrophe( character ) => '\'',
                _ => char.ToLowerInvariant( character )
            } );
        }

        return normalized.ToString();
    }

    private void AddReferences( IReadOnlySet<string> paths, HeuristicDocument source, CancellationToken ct )
    {
        try
        {
            var elements = SourceXml.Read( source.Source, ct ).ToArray();
            AddReferences( paths, source.Path, elements, elements.Any( SourceNavigation.DeclaresBase ) );
        }
        catch ( XmlException )
        {
            _targetsUnknown = true;
        }
    }

    private void AddReferences( IReadOnlySet<string> paths, string path, IReadOnlyList<SourceElement> elements, bool declaresBase )
    {
        _targetsUnknown |= declaresBase;
        foreach ( var element in elements )
        {
            foreach ( var attribute in element.Attributes )
            {
                if ( HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.Local ) && attribute.Namespace is "" or XmlNamespaces.Xlink )
                {
                    AddLink( paths, path, attribute.Value );
                }
                else if ( attribute.Namespace.Length == 0 && ElementAttributes.IdListAttributes.Contains( attribute.Local ) )
                {
                    _targets.UnionWith( attribute.Value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Select( id => ( path, id ) ) );
                }
            }
        }
    }

    private void AddLink( IReadOnlySet<string> paths, string from, string reference )
    {
        try
        {
            if ( SourceNavigation.Resolve( paths, from, reference.Trim() ) is { Fragment: { } fragment } target )
            {
                _targets.Add( ( target.Path, fragment ) );
            }
        }
        catch ( InvalidDataException )
        {
            // A remote reference, or one that leaves the analysed documents, points at nothing the heuristics could change.
        }
    }

    private void AddWords( HeuristicDocumentModel document )
    {
        foreach ( var key in document.Blocks.SelectMany( HeuristicWords.Read ).Select( NormalizeWord ) )
        {
            _words[ key ] = _words.GetValueOrDefault( key ) + 1;
        }
    }

    private void AddMedian( HeuristicDocumentModel document )
    {
        if ( Median( LineLengths( document ) ) is { } median )
        {
            _medians[ document.Path ] = median;
        }
    }

    private static IEnumerable<int> LineLengths( HeuristicDocumentModel document ) => document.Blocks
        .Where( block => block is { RunningText: true, IsLine: true, IsBlank: false } )
        .Select( block => block.VisibleText.Length );

    private static double? Median( IEnumerable<int> lengths )
    {
        var ordered = lengths.Order().ToArray();
        if ( ordered.Length < MinimumLengthSample )
            return null;
        var middle = ordered.Length / 2;
        return ordered.Length % 2 == 1 ? ordered[ middle ] : ( ordered[ middle - 1 ] + ordered[ middle ] ) / 2.0;
    }
}
