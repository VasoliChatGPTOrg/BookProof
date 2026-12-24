using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// Applies the structure detection of a print profile to the output copy (#690, transferred from #453): each detected chapter
/// start and break element receives the class of its break and rule, which <see cref="Css"/> styles in the print, and the
/// first image is left out when the profile asks for it. The book, its table of contents and its navigation stay as they are.
/// </summary>
public static class PrintOutputStructure
{
    /// <summary>An element that starts the next page.</summary>
    public const string PageBreakClass = "bookproof-break-page";

    /// <summary>An element that starts the next right-hand page.</summary>
    public const string RectoBreakClass = "bookproof-break-recto";

    /// <summary>An element that starts the next left-hand page.</summary>
    private const string VersoBreakClass = "bookproof-break-verso";

    /// <summary>A chapter start drawn below a horizontal rule.</summary>
    public const string ChapterRuleClass = "bookproof-chapter-rule";

    /// <summary>The element where reading starts (<c>startXpath</c>), which the PDF opens at (#690, transferred from #453).</summary>
    public const string ReadingStartClass = "bookproof-reading-start";

    private const string StartXPathKey = "startXpath";

    /// <summary>The settings applied here.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ "chapterMark", "breakXpath", StartXPathKey, "removeFirstImage" ];

    /// <summary>The print stylesheet of the structure classes, which holds against what the book states of the same elements.</summary>
    public const string Css = $".{PageBreakClass} {{ break-before: page !important }} .{RectoBreakClass} {{ break-before: recto !important }} "
        + $".{VersoBreakClass} {{ break-before: verso !important }} .{ChapterRuleClass} {{ border-top: 0.5pt solid currentColor !important; padding-top: 0.5em !important }}";

    /// <summary>
    /// The output copy with the profile's chapter marks, breaks, reading start and first-image removal applied, and how many
    /// elements changed. An expression the detection refuses is a refusal, and the copy is returned unchanged; a reading start
    /// expression that selects nothing is a refusal too, and the PDF then opens at its first page.
    /// </summary>
    public static ( BookSnapshot Book, int Changed ) Apply( BookSnapshot book, PrintProfile profile, ICollection<string> refusals, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( refusals );
        var detection = StructureReviewOptions.Read( profile ).Detection;
        var sources = ReadingDocuments( book ).ToDictionary( document => document.Path, document => document.Source, StringComparer.Ordinal );

        OutputStructure structure;
        try
        {
            structure = StructureDetection.Detect( sources.Select( entry => new StructureSource( entry.Key, entry.Value ) ), detection, ct );
        }
        catch ( InvalidDataException refused )
        {
            refusals.Add( refused.Message );
            return ( book, 0 );
        }

        if ( structure.Start is null && !StructureXPath.Parse( detection.StartXpath ).IsOff )
        {
            refusals.Add( ErrorText.Format( PrintText.PrintReadingStartNotFound, detection.StartXpath.Trim() ) );
        }

        ImmutableArray<string> start = [ ReadingStartClass ];
        var changes = structure.Marks
            .Select( mark => ( mark.Element, Remove: false, Classes: Classes( mark ) ) )
            .Concat( structure.Start is { } reading ? [ ( reading, Remove: false, Classes: start ) ] : [] )
            .Where( item => item.Classes.Length > 0 )
            .Concat( structure.RemovedImage is { } image ? [ ( image.Image, Remove: true, Classes: ImmutableArray<string>.Empty ) ] : [] )
            .GroupBy( item => item.Element.Anchor.Path, StringComparer.Ordinal );
        var written = new Dictionary<string, string>( StringComparer.Ordinal );
        var count = 0;
        foreach ( var document in changes )
        {
            var source = sources[ document.Key ];
            var elements = SourceXml.Read( source, ct ).ToDictionary( element => element.Start );
            var edits = new List<( int Start, int Length, string After )>();
            // An element can be both a chapter start and the reading start: one edit gives it every class, and removal wins.
            foreach ( var same in document.GroupBy( item => item.Element.SourceOffset ) )
            {
                if ( !elements.TryGetValue( same.Key, out var element ) )
                    continue;

                var remove = same.Any( item => item.Remove );
                var classes = same.SelectMany( item => item.Classes );
                if ( remove )
                {
                    edits.Add( ( element.Start, element.End - element.Start, "" ) );
                }
                else if ( SourceClassEditing.Replace( source, element, Tokens( element ).Concat( classes ).Distinct( StringComparer.Ordinal ), "" ) is { } change )
                {
                    edits.Add( ( change.Start, change.Length, change.After ) );
                }
            }

            count += edits.Count;
            written[ document.Key ] = SourceText.ApplyEdits( source, edits.OrderBy( edit => edit.Start ), ct );
        }

        return ( book.WithDocuments( written ), count );
    }

    /// <summary>Runs an output-copy step the profile switches on with its toggle; otherwise the copy stays as it is.</summary>
    internal static ( BookSnapshot Book, int Changed ) WhenRequested( BookSnapshot book, PrintProfile profile, string settingKey, Func<( BookSnapshot Book, int Changed )> step )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( profile );
        return PrintProfiles.Value( profile, settingKey ).Flag ? step() : ( book, 0 );
    }

    /// <summary>
    /// The documents of the reading order with their text, each once. A document that cannot be decoded prints as written;
    /// the content steps already report it.
    /// </summary>
    internal static IEnumerable<( string Path, string Source )> ReadingDocuments( BookSnapshot book )
    {
        foreach ( var path in book.ReadingOrder.Distinct( StringComparer.Ordinal ) )
        {
            if ( book.TryGetResource( path, out var bytes ) && Decoded( bytes ) is { } source )
            {
                yield return ( path, source );
            }
        }
    }

    private static string? Decoded( ImmutableArray<byte> bytes )
    {
        try
        {
            return Book.Decode( bytes );
        }
        catch ( Exception error ) when ( error is DecoderFallbackException or InvalidDataException )
        {
            return null;
        }
    }

    private static ImmutableArray<string> Classes( OutputMark mark ) =>
    [
        .. mark.Break switch
        {
            OutputBreak.Page => [ PageBreakClass ],
            OutputBreak.Recto => [ RectoBreakClass ],
            OutputBreak.Verso => [ VersoBreakClass ],
            _ => Array.Empty<string>()
        },
        .. mark.Rule ? [ ChapterRuleClass ] : Array.Empty<string>()
    ];

    /// <summary>The class tokens an element states.</summary>
    internal static IEnumerable<string> Tokens( SourceElement element ) =>
        element.Attribute( MarkupAttributes.Class, "" )?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) ?? [];
}
