using System.Security.Cryptography;
using System.Text;

namespace Vipl.BookProof.References;

/// <summary>The bibliography of the book's cited records in the project style, ready to insert, with what the rendering left out.</summary>
public sealed record GeneratedBibliography( string Heading, string Language, ImmutableArray<CslBibliographyEntry> Entries, int Unresolved,
    ImmutableArray<CslFinding> Findings, int HeadingLevel = BibliographySettings.DefaultHeadingLevel )
{
    /// <summary>Uses the confirmed heading without rendering the previewed entries again.</summary>
    public GeneratedBibliography WithHeading( string heading ) => this with
    {
        Heading = BibliographySettings.ValidHeading( heading )
    };

    public bool Equals( GeneratedBibliography? other ) => other is not null && Heading == other.Heading && HeadingLevel == other.HeadingLevel &&
        Language == other.Language && Unresolved == other.Unresolved && ContentEquality.Same( Entries, other.Entries ) &&
        ContentEquality.Same( Findings, other.Findings );

    public override int GetHashCode() => HashCode.Combine( Heading, HeadingLevel, Language, Unresolved, ContentEquality.Hash( Entries ) );
}

/// <summary>
/// Generates the cited and explicitly included records in the project style's order, as a marked XHTML section.
/// The processor reports empty entries and escapes data text. A manually written bibliography is kept separately.
/// </summary>
public static partial class BibliographyGeneration
{
    /// <summary>The longest heading a generated bibliography accepts.</summary>
    public const int MaximumHeadingLength = BibliographySettings.MaximumHeadingLength;

    private const string SectionId = "bibliography";
    private const string EntryIdPrefix = "bib-";
    private const int EntryIdBytes = 8;

    /// <summary>
    /// Renders the bibliography of the selected scope. No cited or included records, a style without a bibliography, or a
    /// bibliography whose every entry is empty are refused, so no empty section is inserted. The heading is written at
    /// <paramref name="headingLevel"/>, h2 unless the project's bibliography settings (#392) choose another level. It renders in
    /// <paramref name="language"/> where given (<see cref="Language"/>), else in the saved locale or the style's default.
    /// </summary>
    public static GeneratedBibliography Prepare( CitationScope scope, CitationStyleChoice choice, string heading,
        int headingLevel = BibliographySettings.DefaultHeadingLevel, string? language = null, CancellationToken ct = default )
    {
        var trimmed = BibliographySettings.ValidHeading( heading );
        ArgumentOutOfRangeException.ThrowIfLessThan( headingLevel, BibliographySettings.MinimumHeadingLevel );
        ArgumentOutOfRangeException.ThrowIfGreaterThan( headingLevel, BibliographySettings.MaximumHeadingLevel );
        if ( scope.Occurrences.IsEmpty && scope.UncitedItemIds.IsEmpty )
        {
            throw new BookOperationRefusedException( ReferenceUiText.BibliographyHasNoCitations );
        }
        if ( !choice.Option.Style.HasBibliography )
        {
            throw new BookOperationRefusedException( ReferenceUiText.Format( ReferenceUiText.BibliographyStyleHasNone, choice.Option.Title ) );
        }

        var rendering = language is null ? scope.Render( choice, ct ) : scope.Render( choice, language, ct );
        ImmutableArray<CslBibliographyEntry> entries = [ .. rendering.Bibliography.Where( entry => entry.Text.Length > 0 ) ];
        return entries.IsEmpty
            ? throw new BookOperationRefusedException( ReferenceUiText.BibliographyIsEmpty )
            : new( trimmed, rendering.Language, entries, scope.Unresolved, rendering.Findings, headingLevel );
    }

    /// <summary>
    /// The language a generated bibliography renders in (#687, locale consistency with #388): the saved project locale; without one, as
    /// a citation takes the language at its place, the language of the body of the document that holds the bibliography, else the
    /// book's, else the style's default or en-US. The section's own <c>lang</c> is the rendering's, so it is not read; the body's is the
    /// same at insertion and at every refresh.
    /// </summary>
    public static string Language( CitationStyleChoice choice, Book revision, IEnumerable<SourceElement>? document )
    {
        ArgumentNullException.ThrowIfNull( choice );
        ArgumentNullException.ThrowIfNull( revision );
        return choice.LanguageIn( document?.FirstOrDefault( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } ), revision );
    }

    /// <summary>The path of the revision document that holds the generated bibliography, or null when the book has none.</summary>
    public static string? GeneratedIn( Book revision ) => GeneratedIn( revision, CancellationToken.None );

    /// <summary>Finds the first generated bibliography in reading order, checking for cancellation before each chapter.</summary>
    public static string? GeneratedIn( Book revision, CancellationToken ct ) => PlaceIn( revision, ct )?.Path;

    /// <summary>The document of the first generated bibliography in reading order and the ID of its section.</summary>
    internal static ( string Path, string? ElementId )? PlaceIn( Book revision, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        foreach ( var document in revision.Documents )
        {
            ct.ThrowIfCancellationRequested();
            if ( document.Dom.Body?.QuerySelectorAll( BibliographySemantics.GeneratedContainers ).FirstOrDefault( section =>
                BibliographySemantics.IsGeneratedContainer( section.LocalName, section.NamespaceUri, section.GetAttribute( MarkupAttributes.DataBookproofGenerated ),
                    section.GetAttribute( MarkupAttributes.Class ) ) ) is { } generated )
                return ( document.Path, generated.Id );
        }

        return null;
    }

    internal static bool ContainsGeneratedSection( string source, CancellationToken ct ) =>
        SourceXml.Read( source, ct ).Any( IsGeneratedSection );

    /// <summary>
    /// Inserts the bibliography at the caret as one section, between blocks or splitting the paragraph that holds the caret. A
    /// selection, a caret where a section cannot go, a document with a namespace prefix for XHTML and a document that already holds
    /// the generated bibliography are refused. The section and entry IDs do not repeat an ID of the document.
    /// </summary>
    public static SourceStructureResult Insert( string source, int anchor, int active, GeneratedBibliography bibliography, CancellationToken ct = default )
        => Insert( source, anchor, active, bibliography, false, ct );

    /// <summary>Inserts a bibliography using the revision's EPUB markup at the given caret.</summary>
    public static SourceStructureResult Insert( Book revision, string source, int anchor, int active, GeneratedBibliography bibliography, CancellationToken ct = default )
        => Insert( source, anchor, active, bibliography, UsesLegacyMarkup( revision ), ct );

    private static SourceStructureResult Insert( string source, int anchor, int active, GeneratedBibliography bibliography, bool legacy, CancellationToken ct )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        if ( elements.Any( IsGeneratedSection ) )
        {
            throw new InvalidDataException( ReferenceUiText.BibliographyAlreadyInDocument );
        }
        var ids = UsedIds( elements );
        return SourceBreaks.InsertBlock( source,
            elements,
            anchor,
            active,
            prefix => prefix.Length == 0 ? Markup( bibliography, ids, legacy ) : throw new InvalidDataException( ReferenceUiText.BibliographyNeedsDefaultNamespace ),
            new( ReferenceUiText.BibliographyNeedsCaret, ReferenceUiText.BibliographyBelongsBetweenBlocks ) );
    }

    private static bool UsesLegacyMarkup( Book book ) => book.IsEpub && PackageDocument.Read( book ).Root?.Attribute( MarkupAttributes.Version )?.Value == "2.0";

    /// <summary>
    /// The section markup: the heading, then each entry as a paragraph with an ID derived from its record, so that the same record
    /// keeps its ID when the bibliography is generated again. The entries are the processor's safe XHTML phrasing fragments.
    /// </summary>
    private static string Markup( GeneratedBibliography bibliography, HashSet<string> ids, bool legacy )
    {
        var language = XmlSyntax.EscapeAttribute( bibliography.Language );
        var heading = BibliographySettings.TagFor( bibliography.HeadingLevel );
        var container = legacy ? HtmlTags.Div : HtmlTags.Section;
        var attributes = legacy
            ? $"{MarkupAttributes.Class}=\"{BibliographySemantics.SectionClass} {BibliographySemantics.LegacyGeneratedClass}\""
            : $"{MarkupAttributes.Class}=\"{BibliographySemantics.SectionClass}\" {MarkupAttributes.Role}=\"{BibliographySemantics.Role}\" " +
                $"{MarkupAttributes.DataBookproofGenerated}=\"{BibliographySemantics.Generated}\" {MarkupAttributes.Lang}=\"{language}\"";
        List<string> lines =
        [
            $"<{container} {MarkupAttributes.Id}=\"{Unique( SectionId, ids )}\" {attributes} {MarkupAttributes.XmlLang}=\"{language}\">",
            $"<{heading}>{XmlSyntax.EscapeText( bibliography.Heading )}</{heading}>",
            $"<{HtmlTags.Div} {MarkupAttributes.Class}=\"{BibliographySemantics.BodyClass}\">",
            .. EntryParagraphs( bibliography.Entries, ids ).Select( entry => entry.Markup ),
            $"</{HtmlTags.Div}>",
            $"</{container}>"
        ];
        return string.Join( "\n", lines );
    }

    /// <summary>
    /// Each entry as its paragraph, with an ID derived from its record that no ID in <paramref name="ids"/> repeats; the IDs are
    /// reserved there.
    /// </summary>
    private static IEnumerable<( string Id, CslBibliographyEntry Entry, string Markup )> EntryParagraphs( IEnumerable<CslBibliographyEntry> entries,
        HashSet<string> ids, ILookup<string, string>? writtenIds = null )
    {
        return entries
            .Select( entry => ( Entry: entry, Id: ReserveEntryId( entry.ItemId, ids, writtenIds ) ) )
            .Select( item => ( item.Id, item.Entry,
                $"<{HtmlTags.Paragraph} {MarkupAttributes.Id}=\"{item.Id}\" {MarkupAttributes.Class}=\"{BibliographySemantics.EntryClass}\">{item.Entry.Xhtml}</{HtmlTags.Paragraph}>" ) );
    }

    /// <summary>Retains an assigned entry ID on refresh, including a suffix added for a clash that no longer exists.</summary>
    private static string ReserveEntryId( string itemId, HashSet<string> ids, ILookup<string, string>? writtenIds )
    {
        var stem = EntryIdPrefix + Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes( itemId ) ).AsSpan( 0, EntryIdBytes ) );
        return writtenIds?[ stem ].FirstOrDefault( ids.Add ) ?? Unique( stem, ids );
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

    private static bool IsGeneratedSection( SourceElement element ) => element.InBody &&
        BibliographySemantics.IsGeneratedContainer( element.Local, element.Namespace, element.Attribute( MarkupAttributes.DataBookproofGenerated, "" ),
            element.Attribute( MarkupAttributes.Class, "" ) );

    private static HashSet<string> UsedIds( IEnumerable<SourceElement> elements ) =>
        elements.Select( element => element.Id ).OfType<string>().ToHashSet( StringComparer.Ordinal );
}
