using System.Text.RegularExpressions;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string BibliographyHeading = "Literatura <i>&</i>";
    private const string UnapprovedClassFinding = "Unapproved class";
    private const string UnapprovedAttributeFinding = "Unapproved attribute";

    private static void BibliographyRefused( Action operation, string expectedMessage )
    {
        try
        {
            operation();
        }
        catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException )
        {
            SameText( error.Message, expectedMessage );
            return;
        }
        Check( false, "The bibliography should have been refused: " + expectedMessage );
    }

    /// <summary>The styled session with an original book, an uncited library record and a cited title that needs escaping.</summary>
    private static async Task<( EditingSession Session, CitationLibrary Library, byte[] Original )> BibliographySession()
    {
        var original = await Html( "<p>Original</p>" ).ConfigureAwait( false );
        var ( session, library ) = await StyledCitationSession( original ).ConfigureAwait( false );
        var escaped = library with
        {
            Items =
            [
                library.Items[ 0 ],
                library.Items[ 1 ] with
                {
                    Metadata = library.Items[ 1 ].Metadata with
                    {
                        Title = "Tipografija & <prelom>"
                    }
                },
                new( new( "zotero", "personal", "UNCITED" ), new()
                {
                    Type = "book",
                    Title = "Necitirani rukopis",
                    Creators = [ new( "author", "Anonim" ) ]
                } )
            ]
        };
        session.ChangeCitations( library, escaped );
        return ( session, session.Project.Citations, original.OriginalContent.ToArray() );
    }

    private async Task BibliographyChecks()
    {
        // Issue #393 (CSL output over actual document citation scope, not all library items; correct order/deduplication; stable
        // entry IDs; valid XHTML; multi-file and non-Latin citations): the generated section must list each cited record once in
        // the style's order, leave uncited records and lost anchors out, escape data text and keep its entry IDs on regeneration.
        await Test( "The generated bibliography lists each cited record once in the style's order as one safe XHTML section with stable entry IDs",
            async () =>
            {
                var ( session, library, _ ) = await BibliographySession().ConfigureAwait( false );
                var revision = session.Project.After!;
                var scope = CitationScope.Collect( WithRemovedAnchor( library ), revision );
                var bibliography = BibliographyGeneration.Prepare( scope, BundledStyle( ApaStyleId ), "  " + BibliographyHeading + " " );
                SameTexts( bibliography.Entries.Select( entry => entry.Text ), "Nikolić, N. (2020). Tipografija & <prelom>.", "Жић, А. (2024). О читању." );
                Check( bibliography is { Heading: BibliographyHeading, Unresolved: 1, Language: "en-US" }, "The heading, lost citation or language was not kept" );

                var source = revision.GetDocumentSource( "b.xhtml" );
                var caret = source.IndexOf( "</p>", StringComparison.Ordinal ) + "</p>".Length;
                var inserted = BibliographyGeneration.Insert( source, caret, caret, bibliography );
                var section = inserted.Text[ caret .. inserted.Anchor ];
                Check( inserted.Text.StartsWith( source[ .. caret ], StringComparison.Ordinal ) && inserted.Text.EndsWith( source[ caret .. ], StringComparison.Ordinal ) &&
                       inserted.Anchor == inserted.Active && inserted.Anchor == caret + section.Length,
                    "The section was not inserted at the caret alone" );
                Check( section.StartsWith( "<section id=\"bibliography\" class=\"bibliography\" role=\"doc-bibliography\" data-bookproof-generated=\"bibliography\" lang=\"en-US\" xml:lang=\"en-US\">", StringComparison.Ordinal ) &&
                       section.Contains( "<h2>Literatura &lt;i&gt;&amp;&lt;/i&gt;</h2>", StringComparison.Ordinal ) &&
                       section.Contains( "<i>Tipografija &amp; &lt;prelom&gt;</i>", StringComparison.Ordinal ) && !section.Contains( "Necitirani", StringComparison.Ordinal ) &&
                       section.IndexOf( "Nikolić", StringComparison.Ordinal ) < section.IndexOf( "Жић", StringComparison.Ordinal ),
                    "The section is not the escaped bibliography of the cited records in APA order: " + section );
                var ids = EntryIds( section );
                Check( ids.Length == 2 && ids.All( id => id.StartsWith( "bib-", StringComparison.Ordinal ) && id.Length == "bib-".Length + 16 ), "The entries lack derived IDs" );

                var ieee = BibliographyGeneration.Prepare( scope, BundledStyle( IeeeStyleId ), "References" );
                var regenerated = BibliographyGeneration.Insert( source, caret, caret, ieee );
                SameTexts( EntryIds( regenerated.Text ), [ .. ids.Reverse() ] );
                await revision.ReplaceDocumentSourceAsync( "b.xhtml", inserted.Text ).ConfigureAwait( false );
                var exported = await Book.LoadBytesAsync( "bibliography.epub", await revision.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( exported.GetDocumentSource( "b.xhtml" ).Contains( "role=\"doc-bibliography\"", StringComparison.Ordinal ) && BibliographyGeneration.GeneratedIn( exported ) == "b.xhtml",
                    "The exported EPUB did not keep the generated bibliography" );
            } ).ConfigureAwait( false );

        // Issue #393 (valid XHTML; insert as a validated atomic undoable transaction): BookProof writes the generated section's
        // classes and its generated marker itself, so applying an inserted bibliography under the default validation profile must
        // not be refused as unapproved markup; the same names written by hand outside a generated bibliography stay unapproved.
        await Test( "An inserted bibliography applies under the default profile, while its vocabulary outside a generated bibliography stays unapproved",
            async () =>
            {
                var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, "<p>Claim.</p>" ) ).ConfigureAwait( false );
                UseProjectStyle( session, BundledStyle( IeeeStyleId ) );
                var keys = RecordKeys( session );
                var marker = "Claim";
                var caret = buffer.Draft.IndexOf( marker, StringComparison.Ordinal ) + marker.Length;
                await InsertCitation( session, buffer, caret, caret, [ new CitationItem( keys[ 0 ] ) ], style: ProjectStyle( session ) ).ConfigureAwait( false );
                Check( session.Project.Profile.AllowedClasses.SetEquals( new ValidationProfile().AllowedClasses ) && !session.Project.Profile.AllowInlineStyles, "The session does not use the default profile" );

                await InsertRefreshBibliography( session, buffer ).ConfigureAwait( false );
                var applied = session.Project.After!;
                Check( BibliographyGeneration.GeneratedIn( applied ) is not null && applied.GetDocumentSource( InsertionChapter ).Contains( BibliographySemantics.LeftMarginClass, StringComparison.Ordinal ),
                    "The IEEE bibliography with its CSL display classes was not applied" );
                Check( !Inspector.Inspect( applied, session.Project.Profile ).Any( row => row.Name is UnapprovedClassFinding or UnapprovedAttributeFinding ),
                    "The generated bibliography's own markup was reported as unapproved" );

                var handwritten = await Html( $"<p class=\"{BibliographySemantics.EntryClass}\">Entry</p><div {MarkupAttributes.DataBookproofGenerated}=\"{BibliographySemantics.Generated}\">Not a section</div>" ).ConfigureAwait( false );
                var findings = Inspector.Inspect( handwritten, new ValidationProfile() );
                Check( findings.Any( row => row is { Name: UnapprovedClassFinding, Value: "." + BibliographySemantics.EntryClass } ) &&
                       findings.Any( row => row is { Name: UnapprovedAttributeFinding, Value: MarkupAttributes.DataBookproofGenerated } ),
                    "Bibliography vocabulary outside a generated bibliography section was approved" );
            } ).ConfigureAwait( false );

        // Issue #393 (no citations, unresolved record, repeated generation/idempotence; preserve manually authored bibliography;
        // read-only Original refused; original EPUB bytes unchanged): every refusal must leave the book as it was.
        await Test( "Bibliography generation refuses no citations, a style without a bibliography, empty entries, a bad heading or caret and a second generated bibliography",
            async () =>
            {
                var ( session, library, original ) = await BibliographySession().ConfigureAwait( false );
                var revision = session.Project.After!;
                var bytes = ResourceBytes( revision );
                var scope = CitationScope.Collect( library, revision );
                var apa = BundledStyle( ApaStyleId );
                BibliographyRefused( () => BibliographyGeneration.Prepare( CitationScope.Collect( library with
                {
                    Occurrences = []
                }, revision ), apa, "Literatura" ), ErrorText.BibliographyHasNoCitations );
                BibliographyRefused( () => BibliographyGeneration.Prepare( scope, apa, " " ), ErrorText.Format( ErrorText.BibliographyHeadingInvalid, BibliographyGeneration.MaximumHeadingLength ) );
                BibliographyRefused( () => BibliographyGeneration.Prepare( scope, apa, new string( 'L', BibliographyGeneration.MaximumHeadingLength + 1 ) ),
                    ErrorText.Format( ErrorText.BibliographyHeadingInvalid, BibliographyGeneration.MaximumHeadingLength ) );
                var citationOnly = CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( CslStyleSource( "<text variable='title'/>" ) ) );
                BibliographyRefused( () => BibliographyGeneration.Prepare( scope, new( citationOnly, null ), "Literatura" ),
                    ErrorText.Format( ErrorText.BibliographyStyleHasNone, citationOnly.Title ) );
                var documents = CitationScope.Collect( library with
                {
                    Items = [ .. library.Items.Select( item => item with
                    {
                        Metadata = item.Metadata with
                        {
                            Type = null
                        }
                    } ) ]
                }, revision );
                // Chicago notes leaves documents without a publisher or container out of its bibliography.
                BibliographyRefused( () => BibliographyGeneration.Prepare( documents, BundledStyle( ChicagoNotesStyleId ), "Literatura" ), ErrorText.BibliographyIsEmpty );

                var bibliography = BibliographyGeneration.Prepare( scope, apa, "Literatura" );
                var source = revision.GetDocumentSource( "a.xhtml" );
                var paragraph = source.IndexOf( "Prvo", StringComparison.Ordinal );
                BibliographyRefused( () => BibliographyGeneration.Insert( source, paragraph, paragraph + 4, bibliography ), ErrorText.BibliographyNeedsCaret );
                const string heading = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>H</title></head><body><h1 id='bibliography'>Naslov</h1><ul><li>Stavka</li></ul></body></html>";
                var inHeading = heading.IndexOf( "Naslov", StringComparison.Ordinal ) + 2;
                BibliographyRefused( () => BibliographyGeneration.Insert( heading, inHeading, inHeading, bibliography ), ErrorText.BibliographyBelongsBetweenBlocks );
                var inList = heading.IndexOf( "Stavka", StringComparison.Ordinal );
                BibliographyRefused( () => BibliographyGeneration.Insert( heading, inList, inList, bibliography ), ErrorText.BibliographyBelongsBetweenBlocks );
                const string prefixed = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head><h:title>P</h:title></h:head><h:body><h:p>Tekst</h:p></h:body></h:html>";
                var inPrefixed = prefixed.IndexOf( "<h:p>", StringComparison.Ordinal );
                BibliographyRefused( () => BibliographyGeneration.Insert( prefixed, inPrefixed, inPrefixed, bibliography ), ErrorText.BibliographyNeedsDefaultNamespace );

                // A manually written element with the section's ID keeps it; the generated section takes the next free ID.
                var bodyEnd = heading.IndexOf( "</body>", StringComparison.Ordinal );
                var beside = BibliographyGeneration.Insert( heading, bodyEnd, bodyEnd, bibliography ).Text;
                Check( beside.Contains( "<h1 id='bibliography'>Naslov</h1>", StringComparison.Ordinal ) && beside.Contains( "<section id=\"bibliography-2\"", StringComparison.Ordinal ),
                    "The generated section reused or replaced an existing ID" );
                var caret = source.IndexOf( "Prvo", StringComparison.Ordinal );
                var inserted = BibliographyGeneration.Insert( source, caret, caret, bibliography );
                var sectionStart = inserted.Text.IndexOf( "<section", StringComparison.Ordinal );
                Check( sectionStart >= 0 && sectionStart < inserted.Text.IndexOf( "<p id='a1'>", StringComparison.Ordinal ), "A caret at a paragraph's start did not place the section before it" );
                BibliographyRefused( () => BibliographyGeneration.Insert( inserted.Text, 0, 0, bibliography ), ErrorText.BibliographyAlreadyInDocument );
                Check( BibliographyGeneration.GeneratedIn( revision ) is null, "A book without a generated bibliography reported one" );

                Check( SameResources( revision, bytes ) && session.Project.Before!.OriginalContent.SequenceEqual( original ), "Preparing or refusing a bibliography changed a book" );
            } ).ConfigureAwait( false );
    }

    private static string[] EntryIds( string source ) => [ .. BibliographyEntryId().Matches( source ).Select( match => match.Groups[ 1 ].Value ) ];

    [ GeneratedRegex( "<p id=\"(bib-[0-9a-f]+)\" class=\"csl-entry\">" ) ]
    private static partial Regex BibliographyEntryId();
}
