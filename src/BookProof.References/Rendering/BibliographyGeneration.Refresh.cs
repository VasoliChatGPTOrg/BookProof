using System.Globalization;

namespace Vipl.BookProof.References;

public static partial class BibliographyGeneration
{
    /// <summary>A generated entry as the book holds it: its ID, its XHTML content and its text.</summary>
    private sealed record WrittenEntry( string Id, string Content, string Text );

    /// <summary>
    /// Plans the refresh of the generated bibliography in <paramref name="document"/> (#394): its entries become the rendering's, in
    /// the style's order, with the IDs generation derives from their records, and its language the rendering's. With saved
    /// bibliography settings (#392) its heading takes their text and level; without them the heading stays as written. The section, its
    /// ID and every other attribute stay as written, and the section is never moved. A section whose generated structure changed or that
    /// holds content besides its entries, and a rendering without entries, keep the bibliography as written and are reported.
    /// </summary>
    internal static void PlanRefresh( RefreshedDocument document, CslRendering rendering, BibliographySettings? settings, List<CitationRefreshChange> changes,
        List<CitationRefreshKept> kept )
    {
        var section = document.Elements.FirstOrDefault( IsGeneratedSection );
        var body = section is null ? null : Children( document, section ).FirstOrDefault( element => element.Local == HtmlTags.Div && HasClass( element, BibliographySemantics.BodyClass ) );
        var sectionId = section?.Id ?? "";
        if ( section is null || body is null || WrittenEntries( document, body ) is not { } written )
        {
            kept.Add( new( CitationRefreshKeptReason.BibliographyEdited, document.Path, sectionId, section is null ? "" : document.Text( section ), "" ) );
            return;
        }

        if ( settings is not null )
        {
            PlanHeading( document, section, settings, changes, kept );
        }

        ImmutableArray<CslBibliographyEntry> entries = [ .. rendering.Bibliography.Where( entry => entry.Text.Length > 0 ) ];
        if ( entries.IsEmpty )
        {
            kept.Add( new( CitationRefreshKeptReason.RendersEmpty, document.Path, sectionId, document.Text( body ), "" ) );
            return;
        }

        var ids = UsedIds( document.Elements.Where( element => !RefreshedDocument.Contains( body, element ) ) );
        var writtenIds = written.Select( entry => entry.Id ).ToLookup( EntryIdStem, StringComparer.Ordinal );
        var paragraphs = EntryParagraphs( entries, ids, writtenIds ).ToArray();
        var entryChanges = EntryChanges( document.Path, written, paragraphs );
        if ( entryChanges.Count > 0 )
        {
            var content = "\n" + string.Join( "\n", paragraphs.Select( paragraph => paragraph.Markup ) ) + "\n";
            document.Edits.Add( ( body.OpenEnd, body.CloseStart - body.OpenEnd, content ) );
            changes.AddRange( entryChanges );
        }
        if ( LanguageChange( document, section, rendering.Language ) is { } language )
        {
            changes.Add( language );
        }
    }

    private static string EntryIdStem( string id )
    {
        var length = EntryIdPrefix.Length + 2 * EntryIdBytes;
        return id.Length > length && id[ length ] == '-' &&
               int.TryParse( id.AsSpan( length + 1 ), NumberStyles.None, CultureInfo.InvariantCulture, out var suffix ) && suffix >= 2
            ? id[ .. length ]
            : id;
    }

    /// <summary>
    /// The entries that change: added, removed, rendered differently, or moved among the entries that both list. Positions are the
    /// entry's place in the refreshed bibliography, or in the written one for a removed entry.
    /// </summary>
    private static List<CitationRefreshChange> EntryChanges( string path, List<WrittenEntry> written, ( string Id, CslBibliographyEntry Entry, string Markup )[] paragraphs )
    {
        var listed = paragraphs
            .Select( paragraph => paragraph.Id )
            .ToHashSet( StringComparer.Ordinal );
        var before = written
            .Where( entry => listed.Contains( entry.Id ) )
            .Select( ( entry, rank ) => ( entry, rank ) )
            .ToDictionary( pair => pair.entry.Id, StringComparer.Ordinal );
        List<CitationRefreshChange> changes = [];
        var rank = 0;
        for ( var index = 0; index < paragraphs.Length; index ++ )
        {
            var ( id, entry, _ ) = paragraphs[ index ];
            var text = CitationLinks.Visible( entry.Xhtml, 0, entry.Xhtml.Length );
            if ( !before.TryGetValue( id, out var previous ) )
            {
                changes.Add( new( CitationRefreshTarget.BibliographyEntry, path, id, index + 1, "", text ) );
                continue;
            }
            if ( previous.entry.Content != entry.Xhtml || previous.rank != rank )
            {
                changes.Add( new( CitationRefreshTarget.BibliographyEntry, path, id, index + 1, previous.entry.Text, text ) );
            }
            rank ++;
        }

        changes.AddRange( written
            .Select( ( entry, index ) => ( entry, index ) )
            .Where( pair => !listed.Contains( pair.entry.Id ) )
            .Select( pair => new CitationRefreshChange( CitationRefreshTarget.BibliographyEntry, path, pair.entry.Id, pair.index + 1, pair.entry.Text, "" ) ) );
        return changes;
    }

    /// <summary>
    /// The section's first child, its heading, set to the saved heading text and level where either differs, as one change. A section
    /// that does not begin with a heading, and a heading that is empty, written with a namespace prefix or holds markup, keep their
    /// heading and are reported, because rewriting them would lose what the author wrote.
    /// </summary>
    private static void PlanHeading( RefreshedDocument document, SourceElement section, BibliographySettings settings, List<CitationRefreshChange> changes,
        List<CitationRefreshKept> kept )
    {
        var heading = Children( document, section ).FirstOrDefault();
        var wanted = settings.Heading.Trim();
        var tag = settings.HeadingTag;
        if ( heading is null || heading.Empty || heading.Name != heading.Local || !HtmlGrammar.Headings.Contains( heading.Local ) ||
             document.Source.AsSpan( heading.OpenEnd, heading.CloseStart - heading.OpenEnd ).Contains( '<' ) )
        {
            kept.Add( new( CitationRefreshKeptReason.HeadingEdited, document.Path, section.Id ?? "", heading is null ? "" : document.Text( heading ), wanted ) );
            return;
        }

        var text = document.Text( heading );
        if ( text == wanted && heading.Local == tag )
            return;
        if ( heading.Local != tag )
        {
            document.Edits.Add( ( heading.Start + 1, heading.Local.Length, tag ) );
            document.Edits.Add( ( heading.CloseStart + 2, heading.Local.Length, tag ) );
        }
        if ( text != wanted )
        {
            document.Edits.Add( ( heading.OpenEnd, heading.CloseStart - heading.OpenEnd, XmlSyntax.EscapeText( wanted ) ) );
        }
        changes.Add( new( CitationRefreshTarget.BibliographyHeading, document.Path, section.Id ?? "", 0, $"{heading.Local} · {text}", $"{tag} · {wanted}" ) );
    }

    /// <summary>The section's <c>lang</c> and <c>xml:lang</c> set to the rendering's language where they differ, as one change, or null.</summary>
    private static CitationRefreshChange? LanguageChange( RefreshedDocument document, SourceElement section, string language )
    {
        SourceAttribute[] differing =
        [
            .. section.Attributes.Where( attribute => attribute is { Local: MarkupAttributes.Lang, Namespace: "" or XmlNamespaces.Xml } && attribute.Value != language )
        ];
        if ( differing.Length == 0 )
            return null;
        foreach ( var attribute in differing )
        {
            document.Edits.Add( ( attribute.ValueStart, attribute.ValueLength, XmlSyntax.EscapeAttribute( language ) ) );
        }
        return new( CitationRefreshTarget.BibliographyLanguage, document.Path, section.Id ?? "", 0, differing[ 0 ].Value, language );
    }

    /// <summary>The entries of the bibliography body in order, or null when it holds anything besides generated entries and white space.</summary>
    private static List<WrittenEntry>? WrittenEntries( RefreshedDocument document, SourceElement body )
    {
        List<WrittenEntry> entries = [];
        var ids = new HashSet<string>( StringComparer.Ordinal );
        var end = body.OpenEnd;
        foreach ( var child in Children( document, body ) )
        {
            if ( child.Local != HtmlTags.Paragraph || !HasClass( child, BibliographySemantics.EntryClass ) || child.Id is not { Length: > 0 } id ||
                !ids.Add( id ) || !string.IsNullOrWhiteSpace( document.Source[ end .. child.Start ] ) )
                return null;
            entries.Add( new( id, document.Content( child ), document.Text( child ) ) );
            end = child.End;
        }
        return string.IsNullOrWhiteSpace( document.Source[ end .. body.CloseStart ] ) ? entries : null;
    }

    private static IEnumerable<SourceElement> Children( RefreshedDocument document, SourceElement parent ) =>
        document.Elements.Where( element => element.Depth == parent.Depth + 1 && RefreshedDocument.Contains( parent, element ) );

    private static bool HasClass( SourceElement element, string name ) =>
        element.Attribute( MarkupAttributes.Class, "" )?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Contains( name, StringComparer.Ordinal ) == true;
}
