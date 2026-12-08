using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>The bibliography of the book's cited records in the project style, ready to insert, with what the rendering left out.</summary>
public sealed record GeneratedBibliography( string Heading, string Language, ImmutableArray<CslBibliographyEntry> Entries, int Unresolved,
    ImmutableArray<CslFinding> Findings, int HeadingLevel = BibliographySettings.DefaultHeadingLevel )
{
    public bool Equals( GeneratedBibliography? other ) => other is not null && Heading == other.Heading && HeadingLevel == other.HeadingLevel &&
        Language == other.Language && Unresolved == other.Unresolved && ContentEquality.Same( Entries, other.Entries ) &&
        ContentEquality.Same( Findings, other.Findings );

    public override int GetHashCode() => HashCode.Combine( Heading, HeadingLevel, Language, Unresolved, ContentEquality.Hash( Entries ) );
}

/// <summary>
/// Generates the bibliography of the records the book actually cites, in the order the project style sorts them, as one XHTML
/// section placed at the caret of an editable revision document. Library records that no linked citation cites are not listed,
/// an entry the style leaves empty is left out and reported by the processor's findings, and data text stays escaped. A book
/// holds one generated bibliography, marked as generated, so a manually written bibliography is never mistaken for it.
/// </summary>
public static partial class BibliographyGeneration
{
    /// <summary>The longest heading a generated bibliography accepts.</summary>
    public const int MaximumHeadingLength = 200;

    private const string SectionId = "bibliography";
    private const string EntryIdPrefix = "bib-";
    private const int EntryIdBytes = 8;

    /// <summary>
    /// Renders the bibliography of the cited records. A book without linked citations, a style without a bibliography and a
    /// bibliography whose every entry is empty are refused, so no empty section is inserted. The heading is written at
    /// <paramref name="headingLevel"/>, h2 unless the project's bibliography settings (#392) choose another level.
    /// </summary>
    public static GeneratedBibliography Prepare( CitationScope scope, CitationStyleChoice choice, string heading,
        int headingLevel = BibliographySettings.DefaultHeadingLevel, CancellationToken ct = default )
    {
        var trimmed = heading.Trim();
        if ( trimmed.Length is 0 or > MaximumHeadingLength )
        {
            throw new BookOperationRefusedException( ErrorText.Format( ErrorText.BibliographyHeadingInvalid, MaximumHeadingLength ) );
        }
        ArgumentOutOfRangeException.ThrowIfLessThan( headingLevel, BibliographySettings.MinimumHeadingLevel );
        ArgumentOutOfRangeException.ThrowIfGreaterThan( headingLevel, BibliographySettings.MaximumHeadingLevel );
        if ( scope.Occurrences.IsEmpty )
        {
            throw new BookOperationRefusedException( ErrorText.BibliographyHasNoCitations );
        }
        if ( !choice.Option.Style.HasBibliography )
        {
            throw new BookOperationRefusedException( ErrorText.Format( ErrorText.BibliographyStyleHasNone, choice.Option.Title ) );
        }

        var rendering = scope.Render( choice, ct );
        ImmutableArray<CslBibliographyEntry> entries = [ .. rendering.Bibliography.Where( entry => entry.Text.Length > 0 ) ];
        return entries.IsEmpty
            ? throw new BookOperationRefusedException( ErrorText.BibliographyIsEmpty )
            : new( trimmed, rendering.Language, entries, scope.Unresolved, rendering.Findings, headingLevel );
    }

    /// <summary>The path of the revision document that holds the generated bibliography, or null when the book has none.</summary>
    public static string? GeneratedIn( Book revision ) =>
        revision.Documents.FirstOrDefault( document => IsGenerated( revision.GetDocumentSource( document.Path ) ) )?.Path;

    /// <summary>
    /// Inserts the bibliography at the caret as one section, between blocks or splitting the paragraph that holds the caret. A
    /// selection, a caret where a section cannot go, a document with a namespace prefix for XHTML and a document that already holds
    /// the generated bibliography are refused. The section and entry IDs do not repeat an ID of the document.
    /// </summary>
    public static SourceStructureResult Insert( string source, int anchor, int active, GeneratedBibliography bibliography, CancellationToken ct = default )
    {
        if ( IsGenerated( source ) )
        {
            throw new InvalidDataException( ErrorText.BibliographyAlreadyInDocument );
        }
        var ids = new HashSet<string>( IdValue().Matches( source ).Select( match => match.Groups[ 2 ].Value ), StringComparer.Ordinal );
        return SourceBreaks.InsertBlock( source,
            anchor,
            active,
            prefix => prefix.Length == 0 ? Markup( bibliography, ids ) : throw new InvalidDataException( ErrorText.BibliographyNeedsDefaultNamespace ),
            new( ErrorText.BibliographyNeedsCaret, ErrorText.BibliographyBelongsBetweenBlocks ),
            ct );
    }

    /// <summary>
    /// The section markup: the heading, then each entry as a paragraph with an ID derived from its record, so that the same record
    /// keeps its ID when the bibliography is generated again. The entries are the processor's safe XHTML phrasing fragments.
    /// </summary>
    private static string Markup( GeneratedBibliography bibliography, HashSet<string> ids )
    {
        var language = XmlSyntax.EscapeAttribute( bibliography.Language );
        var heading = BibliographySettings.TagFor( bibliography.HeadingLevel );
        List<string> lines =
        [
            $"<{HtmlTags.Section} {MarkupAttributes.Id}=\"{Unique( SectionId, ids )}\" {MarkupAttributes.Class}=\"{BibliographySemantics.SectionClass}\" " +
                $"{MarkupAttributes.Role}=\"{BibliographySemantics.Role}\" {MarkupAttributes.DataBookproofGenerated}=\"{BibliographySemantics.Generated}\" " +
                $"{MarkupAttributes.Lang}=\"{language}\" {MarkupAttributes.XmlLang}=\"{language}\">",
            $"<{heading}>{XmlSyntax.EscapeText( bibliography.Heading )}</{heading}>",
            $"<{HtmlTags.Div} {MarkupAttributes.Class}=\"{BibliographySemantics.BodyClass}\">",
            .. EntryParagraphs( bibliography.Entries, ids ).Select( entry => entry.Markup ),
            $"</{HtmlTags.Div}>",
            $"</{HtmlTags.Section}>"
        ];
        return string.Join( "\n", lines );
    }

    /// <summary>
    /// Each entry as its paragraph, with an ID derived from its record that no ID in <paramref name="ids"/> repeats; the IDs are
    /// reserved there.
    /// </summary>
    private static IEnumerable<( string Id, CslBibliographyEntry Entry, string Markup )> EntryParagraphs( IEnumerable<CslBibliographyEntry> entries, HashSet<string> ids )
    {
        return entries
            .Select( entry => ( Entry: entry, Id: Unique( EntryIdPrefix + Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes( entry.ItemId ) ).AsSpan( 0, EntryIdBytes ) ), ids ) ) )
            .Select( item => ( item.Id, item.Entry,
                $"<{HtmlTags.Paragraph} {MarkupAttributes.Id}=\"{item.Id}\" {MarkupAttributes.Class}=\"{BibliographySemantics.EntryClass}\">{item.Entry.Xhtml}</{HtmlTags.Paragraph}>" ) );
    }

    /// <summary>The ID, or the ID with the first free numeric suffix; the result is reserved in <paramref name="ids"/>.</summary>
    private static string Unique( string id, HashSet<string> ids )
    {
        var candidate = id;
        for ( var suffix = 2; !ids.Add( candidate ); suffix ++ )
        {
            candidate = $"{id}-{suffix}";
        }
        return candidate;
    }

    private static bool IsGenerated( string source ) => GeneratedMarker().IsMatch( source );

    [ GeneratedRegex( @"\s" + MarkupAttributes.DataBookproofGenerated + @"\s*=\s*([""'])" + BibliographySemantics.Generated + @"\1", RegexOptions.CultureInvariant ) ]
    private static partial Regex GeneratedMarker();

    [ GeneratedRegex( @"\sid\s*=\s*([""'])(.*?)\1", RegexOptions.CultureInvariant | RegexOptions.Singleline ) ]
    private static partial Regex IdValue();
}
