using AngleSharp.Dom;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The profile's CSS settings as one print layout applies them (#450): which style attributes the flow keeps, the
/// stylesheets without the filtered declarations, and the print-only CSS that comes after the book's own. It changes
/// only the copies the layout reads; what it leaves out or cannot do is a finding of the layout.
/// </summary>
internal sealed class PrintStyles( PrintStylePolicy policy, PrintExtraCss printOnly, bool decomposesLigatures )
{
    private const string UnicodeLigaturesKey = "keepLigatures";

    /// <summary>The most lines a finding names; a longer list ends with the count it already states.</summary>
    private const int NamedLines = 10;

    /// <summary>
    /// What the readings of each styled text kept as written, by its origin and its text as the book holds it: one stylesheet
    /// may be read more than once, as a file and as text, and the same text in the same place counts once.
    /// </summary>
    private readonly Dictionary<( string Origin, string Source ), StyleSourceNotes> _notes = [];

    internal static PrintStyles Read( PrintProfile profile ) =>
        new( PrintStylePolicy.Read( profile ), PrintExtraCss.Read( profile ), !PrintProfiles.Value( profile, UnicodeLigaturesKey ).Flag );

    /// <summary>These styles with the book's absolute font sizes following the profile's base size (#447); what they count starts again.</summary>
    internal PrintStyles Rescaling( PrintFontScale scale ) => new( policy.WithFontScale( scale ), printOnly, decomposesLigatures );

    /// <summary>
    /// Prints the letters of Unicode ligature characters where the profile does not keep them (#447). Only the copy the
    /// flow is built from changes; the book keeps its characters.
    /// </summary>
    internal void ApplyToText( IDocument document )
    {
        if ( !decomposesLigatures || document.Body is not { } body )
            return;
        foreach ( var text in body.Descendants<IText>() )
        {
            var letters = PrintFontStyle.DecomposeLigatures( text.Data );
            if ( letters.Length != text.Data.Length )
            {
                text.Data = letters;
            }
        }
    }

    /// <summary>The print-only CSS that may be used, which applies after every stylesheet of the book.</summary>
    internal string PrintOnlyCss => printOnly.Css;

    /// <summary>The style rules of the print-only CSS, which stand behind the settings of the profile too.</summary>
    internal string PrintOnlyRules => printOnly.StyleRules;

    /// <summary>Drops or filters the style attributes of a document the flow is built from.</summary>
    internal void ApplyToStyleAttributes( IDocument document, string path )
    {
        foreach ( var element in document.QuerySelectorAll( "[" + MarkupAttributes.Style + "]" ) )
        {
            var style = element.GetAttribute( MarkupAttributes.Style )!;
            if ( policy.InlineStyle( style ) is not { } kept )
            {
                element.RemoveAttribute( MarkupAttributes.Style );
                continue;
            }

            Note( kept, path, style, false );
            if ( kept.Changed )
            {
                element.SetAttribute( MarkupAttributes.Style, kept.Text );
            }
        }
    }

    /// <summary>A stylesheet as the print uses it.</summary>
    /// <param name="css">The stylesheet's text as the book holds it.</param>
    /// <param name="origin">The book path of the stylesheet, or of the document whose style element holds it.</param>
    internal string Stylesheet( string css, string origin ) => Stylesheet( css, origin, false );

    /// <param name="css">The stylesheet's text.</param>
    /// <param name="origin">The book path the text comes from.</param>
    /// <param name="isFile">Whether the text is the whole file at <paramref name="origin"/>, so that its lines are the file's lines.</param>
    private string Stylesheet( string css, string origin, bool isFile )
    {
        var filtered = policy.Stylesheet( css );
        Note( filtered, origin, css, isFile );
        return filtered.Text;
    }

    /// <summary>The bytes of a stylesheet resource as the print uses it; bytes that do not decode and a stylesheet nothing changes are served as they are.</summary>
    /// <param name="bytes">The stylesheet as the book holds it.</param>
    /// <param name="path">Its book path.</param>
    /// <param name="use">What the flow makes of its text for the documents that use it.</param>
    internal ImmutableArray<byte> Stylesheet( ImmutableArray<byte> bytes, string path, Func<string, string> use )
    {
        try
        {
            var css = Book.Decode( bytes );
            var used = use( Stylesheet( css, path, true ) );
            return used == css ? bytes : [ .. Encoding.UTF8.GetBytes( used ) ];
        }
        catch ( DecoderFallbackException )
        {
            return bytes;
        }
    }

    /// <summary>
    /// What the CSS settings could not do as stated: ignored property names, unused print-only CSS, shorthands kept as written
    /// and, by source with the lines of a stylesheet file (#689, transferred from #587), line heights the minimum could not
    /// compare and shorthands that keep a colour the colour filter takes out.
    /// </summary>
    internal IEnumerable<PrintFinding> Findings()
    {
        foreach ( var message in policy.UnusablePropertyMessages )
        {
            yield return new( PrintFindingKind.StyleFilterNameIgnored, message );
        }

        foreach ( var problem in printOnly.Problems )
        {
            yield return new( PrintFindingKind.PrintOnlyCssNotUsed, problem.Message );
        }

        var sources = _notes
            .GroupBy( note => note.Key.Origin, note => note.Value, StringComparer.Ordinal )
            .OrderBy( source => source.Key, StringComparer.Ordinal )
            .ToArray();
        foreach ( var source in sources.Where( source => source.Sum( note => note.Text.NotExpanded ) > 0 ) )
        {
            yield return new( PrintFindingKind.ShorthandNotExpanded, ErrorText.Format( PrintText.PrintShorthandsNotExpanded, source.Sum( note => note.Text.NotExpanded ), source.Key ), source.Key );
        }

        foreach ( var source in sources )
        {
            if ( source.Sum( note => note.Text.NotRaised ) is > 0 and var notRaised )
            {
                yield return new( PrintFindingKind.LineHeightNotCompared,
                    ErrorText.Format( PrintText.PrintLineHeightsNotCompared, notRaised, Place( source.Key, source.SelectMany( note => note.Lines( note.Text.NotRaisedAt ) ) ) ),
                    source.Key );
            }

            if ( source.Sum( note => note.Text.NotFiltered ) is > 0 and var notFiltered )
            {
                yield return new( PrintFindingKind.ColorShorthandNotFiltered,
                    ErrorText.Format( PrintText.PrintColorShorthandsNotFiltered, notFiltered, Place( source.Key, source.SelectMany( note => note.Lines( note.Text.NotFilteredAt ) ) ) ),
                    source.Key );
            }
        }
    }

    /// <summary>A source as a finding names it: its book path, and the lines of a stylesheet file where they are known.</summary>
    private static string Place( string origin, IEnumerable<int> lines )
    {
        int[] known = [ .. lines.Where( line => line > 0 ).Distinct().Order().Take( NamedLines ) ];
        return known.Length == 0 ? origin : ErrorText.Format( PrintText.PrintStyleSourceLines, origin, string.Join( ", ", known ) );
    }

    /// <summary>Notes what a reading of a styled text kept as written; a reading of the whole file makes its lines known.</summary>
    private void Note( PrintStyleText text, string origin, string source, bool isFile )
    {
        if ( text.NotExpanded + text.NotRaised + text.NotFiltered == 0 )
            return;
        var known = _notes.TryGetValue( ( origin, source ), out var noted ) && noted.IsFile;
        _notes[ ( origin, source ) ] = new( text, source, isFile || known );
    }

    /// <summary>What the readings of one styled text kept as written, and whether the text is the whole file at its origin, so that its lines are the file's lines.</summary>
    private sealed record StyleSourceNotes( PrintStyleText Text, string Source, bool IsFile )
    {
        /// <summary>The lines of the offsets in a file, or zero for each where the text is not a whole file.</summary>
        public IEnumerable<int> Lines( ImmutableArray<int> offsets ) => offsets.Select( offset => IsFile ? Source.AsSpan( 0, offset ).Count( '\n' ) + 1 : 0 );
    }
}
