using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>
/// Removes repeated fake margins from the output copy (#690, transferred from #453 <c>fakeMargins</c>, "Remove repeated fake
/// margins"): a converted book often indents every paragraph from both sides through its stylesheet to imitate the margins of a
/// page. When most paragraphs of the book take the same nonzero left or right margin from the stylesheets, those paragraphs get
/// a class that <see cref="Css"/> sets back to zero in the print; a margin few paragraphs share, such as a block quotation's,
/// is a real one and stays. The book and its stylesheets stay as they are.
/// </summary>
public static partial class PrintOutputFakeMargins
{
    /// <summary>The profile setting that asks for it.</summary>
    public const string SettingKey = "fakeMargins";

    /// <summary>A paragraph whose left margin is a fake one.</summary>
    public const string LeftClass = "bookproof-no-fake-margin-left";

    /// <summary>A paragraph whose right margin is a fake one.</summary>
    public const string RightClass = "bookproof-no-fake-margin-right";

    /// <summary>The share of the book's paragraphs that must take the same margin for it to count as the page's, not the text's.</summary>
    private const double RepeatedShare = 0.5;

    /// <summary>The fewest paragraphs that show a repetition; in a shorter text a shared margin says nothing about the layout.</summary>
    private const int MinimumParagraphs = 6;

    /// <summary>The print stylesheet of the removal classes.</summary>
    public const string Css = $".{LeftClass} {{ margin-left: 0 !important }} .{RightClass} {{ margin-right: 0 !important }}";

    private static readonly ( string Property, string Class )[] Sides = [ ( "margin-left", LeftClass ), ( "margin-right", RightClass ) ];

    /// <summary>The output copy with repeated fake margins removed, and how many paragraphs lost one.</summary>
    public static ( BookSnapshot Book, int Changed ) Apply( BookSnapshot book, PrintProfile profile, CancellationToken ct = default ) =>
        PrintOutputStructure.WhenRequested( book, profile, SettingKey, () => Unmargin( book, ct ) );

    private static ( BookSnapshot Book, int Changed ) Unmargin( BookSnapshot book, CancellationToken ct )
    {
        var sources = PrintOutputStructure.ReadingDocuments( book ).ToDictionary( document => document.Path, document => document.Source, StringComparer.Ordinal );
        var paragraphs = sources.SelectMany( document => StylesheetMargins( document.Key, document.Value, book.Resources, ct ) ).ToList();

        var removed = Removed( paragraphs );
        return Write( book, sources, removed, ct );
    }

    /// <summary>The stylesheet margins of each paragraph of one document, side by side.</summary>
    private static IEnumerable<Paragraph> StylesheetMargins( string path, string source, IReadOnlyDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
    {
        using var model = DesignDocument.WithResources( source, path, resources );
        var cascade = CssInspection.StylesheetCascade( model, path );
        var found = new List<Paragraph>();
        foreach ( var element in model.Body?.QuerySelectorAll( HtmlTags.Paragraph ) ?? Enumerable.Empty<IElement>() )
        {
            ct.ThrowIfCancellationRequested();
            if ( DesignDocument.SourceStart( element ) is { } start )
            {
                found.Add( new( path, start, [ .. Sides.Select( side => Nonzero( cascade( element, side.Property )?.Value ) ) ] ) );
            }
        }

        return found;
    }

    /// <summary>Per paragraph, the classes of the sides whose margin most of the book's paragraphs share.</summary>
    private static Dictionary<( string Path, int Start ), List<string>> Removed( List<Paragraph> paragraphs )
    {
        var removed = new Dictionary<( string Path, int Start ), List<string>>();
        if ( paragraphs.Count < MinimumParagraphs )
            return removed;
        for ( var side = 0; side < Sides.Length; side ++ )
        {
            var index = side;
            var repeated = paragraphs
                .Where( paragraph => paragraph.Margins[ index ] is not null )
                .GroupBy( paragraph => paragraph.Margins[ index ], StringComparer.OrdinalIgnoreCase )
                .MaxBy( group => group.Count() );
            if ( repeated is null || repeated.Count() < paragraphs.Count * RepeatedShare )
                continue;
            foreach ( var paragraph in repeated )
            {
                var key = ( paragraph.Path, paragraph.Start );
                if ( !removed.TryGetValue( key, out var classes ) )
                {
                    removed[ key ] = classes = [];
                }

                classes.Add( Sides[ index ].Class );
            }
        }

        return removed;
    }

    private static ( BookSnapshot Book, int Changed ) Write( BookSnapshot book, Dictionary<string, string> sources, Dictionary<( string Path, int Start ), List<string>> removed,
        CancellationToken ct )
    {
        var written = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var document in removed.GroupBy( entry => entry.Key.Path, StringComparer.Ordinal ) )
        {
            var source = sources[ document.Key ];
            var elements = SourceXml.Read( source, ct ).ToDictionary( element => element.Start );
            var edits = document
                .Where( entry => elements.ContainsKey( entry.Key.Start ) )
                .Select( entry => ( Element: elements[ entry.Key.Start ], Classes: entry.Value ) )
                .Select( item => SourceClassEditing.Replace( source, item.Element, PrintOutputStructure.Tokens( item.Element ).Concat( item.Classes ).Distinct( StringComparer.Ordinal ), "" ) )
                .OfType<SourceCleanupChange>()
                .Select( change => ( change.Start, change.Length, change.After ) )
                .OrderBy( edit => edit.Start )
                .ToList();
            written[ document.Key ] = SourceText.ApplyEdits( source, edits, ct );
        }

        return ( written.Count == 0 ? book : book.WithDocuments( written ), removed.Count );
    }

    // A margin that moves the text: not zero in any unit and not automatic.
    private static string? Nonzero( string? value ) => value?.Trim() is { Length: > 0 } stated && !ZeroLength().IsMatch( stated ) ? stated : null;

    [ GeneratedRegex( @"^(?:[-+]?0*(?:\.0*)?(?:[a-z]+|%)?|auto|initial|inherit|unset)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex ZeroLength();

    private sealed record Paragraph( string Path, int Start, ImmutableArray<string?> Margins );
}
