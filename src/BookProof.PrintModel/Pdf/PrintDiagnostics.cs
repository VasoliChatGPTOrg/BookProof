using System.Collections.Frozen;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.PrintModel;

/// <summary>A finding of a print as its diagnostics keep it (#596): its kind, its explanation and where it is, where known.</summary>
public sealed record PrintDiagnosticFinding( string Kind, string Message, string? DocumentPath, int? PageIndex );

/// <summary>One laid-out line of the layout stage: its text and where it is on its page, in points from the top-left corner.</summary>
public sealed record PrintStageLine( string Text, double Left, double Top, double Width, double Height );

/// <summary>One page of the layout stage: its index, its size in points and its lines in reading order.</summary>
public sealed record PrintStagePage( int Index, double WidthPoints, double HeightPoints, ImmutableArray<PrintStageLine> Lines );

/// <summary>
/// The stages of one conversion that <c>debugStages</c> keeps for the diagnostics (#596): the prepared markup the engine
/// laid out (indented where <c>pdfPretty</c> asks), the print stylesheet the profile added to the book's own, and the layout.
/// </summary>
public sealed record PrintStages( string PreparedMarkup, string PrintStylesheet, ImmutableArray<PrintStagePage> Layout );

/// <summary>Everything one print's diagnostics are written from (#596).</summary>
public sealed record PrintDiagnosticsContent( PrintProfile Profile,
    string Surface,
    int PageCount,
    int SheetCount,
    PrintPdfInspection? Inspection,
    ImmutableArray<PrintPdfCheck> Checks,
    ImmutableArray<PrintDiagnosticFinding> Findings,
    PrintStages? Stages,
    string Report );

/// <summary>
/// The diagnostics of one print as a ZIP file the user saves (#596). Without the book's text, which is the default, they
/// hold nothing the book states: the settings that are free text, the explanations of findings (which quote the book), the
/// paths of its documents, the text and attribute values of the prepared markup, the strings and addresses of the
/// stylesheet and the text of the layout are left out or replaced by their length; the PDF's checks, fonts, boxes and
/// images, which come from the file and the system, stay. With the book's text, chosen by the user, everything is as it
/// is. The same content gives the same bytes. <c>verbose</c> decides how much of the file's inspection and the layout is written.
/// </summary>
public static partial class PrintDiagnostics
{
    public const string Extension = ".zip";

    /// <summary>The time every entry states, so that the same diagnostics give the same bytes.</summary>
    private static readonly DateTimeOffset EntryTime = new( 2000, 1, 1, 0, 0, 0, TimeSpan.Zero );

    /// <summary>The attributes of the prepared markup that carry structure and style rather than the book's words; every other value is replaced.</summary>
    private static readonly FrozenSet<string> StructuralAttributes = FrozenSet.Create( StringComparer.Ordinal, "class", "lang", "dir", "role", "type", "colspan", "rowspan", "scope" );

    private const string RedactedFormat = "[{0}]";

    /// <summary>Writes the diagnostics; <paramref name="includesBookText"/> is the user's choice to include what the book states.</summary>
    public static byte[] Write( PrintDiagnosticsContent content, bool includesBookText )
    {
        ArgumentNullException.ThrowIfNull( content );
        var detail = PrintPdfSettings.Read( content.Profile ).Detail;
        List<( string Name, string Text )> entries =
        [
            ( "README.txt", includesBookText ? PrintModelText.PrintDiagnosticsWithBookText : PrintModelText.PrintDiagnosticsWithoutBookText ),
            ( "summary.txt", Lines( $"profile = {content.Profile.Name}",
                $"surface = {content.Surface}",
                $"pages = {content.PageCount}",
                $"sheets = {content.SheetCount}",
                $"detail = {detail}",
                $"bookText = {includesBookText}" ) ),
            ( "settings.txt", Settings( content.Profile, includesBookText ) ),
            ( "checks.txt", Lines( [ .. content.Checks.Select( check => $"{check.Severity}: {check.Message}" ) ] ) ),
            ( "inspection.txt", content.Inspection is { } inspection ? Inspection( inspection, detail ) : Lines( PrintModelText.ThePrintPdfCannotBeReadBack ) ),
            ( "findings.txt", Lines( [ .. content.Findings.Select( finding => Finding( finding, includesBookText ) ) ] ) )
        ];
        if ( includesBookText )
        {
            entries.Add( ( "report.txt", content.Report ) );
        }

        if ( content.Stages is { } stages )
        {
            entries.Add( ( "stages/prepared.xhtml", includesBookText ? stages.PreparedMarkup : RedactedMarkup( stages.PreparedMarkup ) ) );
            entries.Add( ( "stages/print.css", includesBookText ? stages.PrintStylesheet : RedactedCss( stages.PrintStylesheet ) ) );
            entries.Add( ( "stages/layout.txt", Layout( stages.Layout, detail, includesBookText ) ) );
        }

        using var output = new MemoryStream();
        using ( var archive = new ZipArchive( output, ZipArchiveMode.Create, leaveOpen: true ) )
        {
            foreach ( var ( name, text ) in entries )
            {
                var entry = archive.CreateEntry( name, CompressionLevel.Optimal );
                entry.LastWriteTime = EntryTime;
                using var writer = new StreamWriter( entry.Open(), new UTF8Encoding( false ) );
                writer.Write( text );
            }
        }

        return output.ToArray();
    }

    /// <summary>The PDF and diagnostics settings with whether this version applies them, then every other setting the profile states; free text only with the book's text.</summary>
    private static string Settings( PrintProfile profile, bool includesBookText )
    {
        var pdf = PrintPdfSettings.Read( profile );
        var listed = PrintPdfSettings.SettingKeys.Select( key => $"{key} = {PrintProfiles.Value( profile, key )} ({( pdf.NotApplied.Contains( key ) ? "not applied" : "applied" )})" );
        var stated = PrintProfiles.Modified( profile )
            .Where( key => !PrintPdfSettings.SettingKeys.Contains( key ) )
            .Select( key => $"{key} = {Value( key, PrintProfiles.Value( profile, key ) )}" );
        return Lines( [ .. listed, "", .. stated ] );

        string Value( string key, PrintSettingValue value ) => includesBookText || PrintSettingRegistry.Find( key )?.Kind is not ( PrintSettingKind.Text or PrintSettingKind.LongText or PrintSettingKind.File )
            ? value.ToString()
            : Redacted( value.Text.Length );
    }

    private static string Inspection( PrintPdfInspection inspection, PrintDiagnosticsDetail detail )
    {
        List<string> lines =
        [
            $"pages = {inspection.Pages.Length}",
            $"claims = pdfA:{inspection.Claims.PdfA ?? "none"} pdfUA:{inspection.Claims.PdfUa?.ToString( CultureInfo.InvariantCulture ) ?? "none"} xmp:{inspection.Claims.HasXmpMetadata} outputIntent:{inspection.Claims.HasOutputIntent}",
            $"structure = tree:{inspection.Structure.HasStructureTree} marked:{inspection.Structure.Marked} elements:{inspection.Structure.ElementCount} language:{inspection.Structure.Language} displaysTitle:{inspection.Structure.DisplaysTitle}",
            .. inspection.Structure.Elements.OrderBy( type => type.Key, StringComparer.Ordinal ).Select( type => $"element {type.Key} = {type.Value}" ),
            .. inspection.Fonts.Select( font => $"font {font.Name} type:{font.Type} embedded:{font.Embedded} subset:{font.Subset}" ),
            $"images = {inspection.Images.Length}"
        ];
        if ( detail < PrintDiagnosticsDetail.Detailed )
            return Lines( [ .. lines ] );
        lines.AddRange( inspection.Pages.Select( page => $"page {page.Index + 1} media:{Box( page.Media )} crop:{Box( page.Crop )} trim:{Box( page.Trim )} bleed:{Box( page.Bleed )}" ) );
        lines.AddRange( inspection.Images.Select( image => string.Create( CultureInfo.InvariantCulture,
            $"image {image.Object} page:{image.PageIndex + 1} pixels:{image.PixelWidth}x{image.PixelHeight} encoding:{image.Encoding} drawn:{image.WidthPoints:0.##}x{image.HeightPoints:0.##}pt ppi:{image.Resolution:0}" ) ) );

        return Lines( [ .. lines ] );

        static string Box( PrintPdfBox? box ) => box is { } stated ? string.Create( CultureInfo.InvariantCulture, $"[{stated.Left:0.##} {stated.Bottom:0.##} {stated.Right:0.##} {stated.Top:0.##}]" ) : "none";
    }

    private static string Finding( PrintDiagnosticFinding finding, bool includesBookText )
    {
        var page = finding.PageIndex is { } index ? ( index + 1 ).ToString( CultureInfo.InvariantCulture ) : "-";
        return includesBookText ? $"{finding.Kind} | page {page} | {finding.DocumentPath ?? "-"} | {finding.Message}" : $"{finding.Kind} | page {page}";
    }

    private static string Layout( ImmutableArray<PrintStagePage> pages, PrintDiagnosticsDetail detail, bool includesBookText )
    {
        List<string> lines = [];
        foreach ( var page in pages )
        {
            lines.Add( string.Create( CultureInfo.InvariantCulture, $"page {page.Index + 1} {page.WidthPoints:0.##}x{page.HeightPoints:0.##}pt lines:{page.Lines.Length}" ) );
            if ( detail < PrintDiagnosticsDetail.Trace )
                continue;

            lines.AddRange( page.Lines.Select( line => string.Create( CultureInfo.InvariantCulture,
                $"  [{line.Left:0.##} {line.Top:0.##} {line.Width:0.##} {line.Height:0.##}] {( includesBookText ? line.Text : Redacted( line.Text.Length ) )}" ) ) );
        }

        return Lines( [ .. lines ] );
    }

    /// <summary>The prepared markup indented to be read (<c>pdfPretty</c>); markup that is not well-formed stays as it is.</summary>
    public static string Indented( string markup ) => Parsed( markup )?.ToString() ?? markup;

    /// <summary>The prepared markup with its elements and structural attributes, every text and other attribute value replaced by its length, and no comments.</summary>
    private static string RedactedMarkup( string markup )
    {
        if ( Parsed( markup ) is not { } document )
            return Redacted( markup.Length );

        foreach ( var node in document.DescendantNodes().ToList() )
        {
            switch ( node )
            {
                case XComment or XProcessingInstruction or XDocumentType:
                    node.Remove();
                    break;
                case XText { Parent.Name.LocalName: "style" } text:
                    text.Value = RedactedCss( text.Value );
                    break;
                case XText text when !string.IsNullOrWhiteSpace( text.Value ):
                    text.Value = Redacted( text.Value.Length );
                    break;
                case XElement element:
                    foreach ( var attribute in element.Attributes().Where( attribute => !attribute.IsNamespaceDeclaration && !StructuralAttributes.Contains( attribute.Name.LocalName ) ) )
                    {
                        attribute.Value = Redacted( attribute.Value.Length );
                    }

                    break;
            }
        }

        return document.ToString();
    }

    private static XDocument? Parsed( string markup )
    {
        try
        {
            using var reader = XmlReader.Create( new StringReader( markup ), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null
            } );
            return XDocument.Load( reader );
        }
        catch ( XmlException )
        {
            return null;
        }
    }

    /// <summary>A stylesheet without its comments, strings and addresses, which can hold the book's words and paths; selectors and declarations stay.</summary>
    private static string RedactedCss( string css ) => CssAddress().Replace( CssString().Replace( CssComment().Replace( css, "" ), "\"…\"" ), "url(…)" );

    private static string Redacted( int length ) => string.Format( CultureInfo.InvariantCulture, RedactedFormat, length );

    private static string Lines( params string[] lines ) => string.Join( "\n", lines ) + "\n";

    [ GeneratedRegex( @"/\*.*?\*/", RegexOptions.Singleline ) ]
    private static partial Regex CssComment();

    [ GeneratedRegex( """("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*')""", RegexOptions.Singleline ) ]
    private static partial Regex CssString();

    [ GeneratedRegex( @"url\(\s*[^)]*\)", RegexOptions.IgnoreCase ) ]
    private static partial Regex CssAddress();
}
