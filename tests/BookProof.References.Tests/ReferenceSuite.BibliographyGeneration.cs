using System.Text.RegularExpressions;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    private const string BibliographyHeading = "Literatura <i>&</i>";
    private const string InlineStyleFinding = "Inline style";
    private const string UnapprovedClassFinding = "Unapproved class";

    /// <summary>The document of <see cref="BibliographySession"/> that holds the citations and receives the bibliography.</summary>
    private const string BibliographyDocument = "b.xhtml";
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
        var original = await Html( "<p>Original</p>" );
        var ( session, library ) = await StyledCitationSession( original );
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
        return ( session, session.Project.Citations, [ .. original.OriginalContent ] );
    }

    /// <summary>
    /// The bibliography session with the bundled APA style as the project style and no saved locale, its style, its revision and the
    /// source of <see cref="BibliographyDocument"/>.
    /// </summary>
    private static async Task<( EditingSession Session, CitationStyleChoice Style, Book Book, string Source )> ApaBibliographySession()
    {
        var ( session, _, _ ) = await BibliographySession();
        var style = BundledStyle( ApaStyleId );
        UseProjectStyle( session, style );
        var book = session.Project.After!;
        return ( session, style, book, book.GetDocumentSource( BibliographyDocument ) );
    }

    private async Task BibliographyGenerationChecks()
    {
        // #393: a draft-only bibliography reads a snapshot of valid chapter edits, even if a different
        // chapter is invalid or the reader changes the source again before citation resolution finishes.
        await Test( "Caret citation scope reads the captured valid drafts without applying or discarding later edits",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession();
                var revision = session.Project.After!;
                var first = session.Open( BookSide.Revision, "a.xhtml" );
                var second = session.Open( BookSide.Revision, "b.xhtml" );
                var saved = first.Draft;
                session.UpdateDraft( first, saved.Replace( "(Nikolić 2020)", "", StringComparison.Ordinal ) );
                session.UpdateDraft( second, "<broken" );
                var reading = session.CollectDraftCitationsAsync();
                session.UpdateDraft( first, saved );
                var version = session.ChangeVersion;

                var scope = await reading;
                Check( scope is { Occurrences.Length: 2, Unresolved: 1, Items.Length: 1 } &&
                       scope.Occurrences.All( occurrence => occurrence.Items.Single().Key == ZicRecord ),
                    "The scope lost the committed citation in the invalid chapter or kept the removed citation" );
                Check( second is { Error: not null, Draft: "<broken" } && first.Draft == saved && session.ChangeVersion == version &&
                       ReferenceEquals( session.Project.Citations, library ) && revision.GetDocumentSource( first.Path ) == saved,
                    "Reading citation scope changed the book, library or drafts" );
            } );

        // Issue #393 (optional uncited explicitly included records, portable settings, stable IDs): a selected record belongs
        // in Insert and Refresh, including for a book without linked citations. Choosing a cited record again adds no duplicate.
        await Test( "Bibliography includes only cited and explicitly selected records and keeps the choice after reopening",
            async () =>
            {
                var ( session, library, _ ) = await BibliographySession();
                var cited = library.Items[ 0 ].Key;
                var uncited = library.Items[ ^ 1 ].Key;
                BibliographySettings settings = new( "Literatura", Placement: BibliographyPlacement.EndOfBook )
                {
                    AdditionalItems = [ cited, uncited ]
                };
                SaveBibliographySettings( session, settings );
                var reopened = await SavedAndReopened( session.Project );
                Check( reopened.Citations.Bibliography == settings, "Reopening lost the included bibliography records" );
                var older = await SavedAndReopened( session.Project, path => RewriteProjectManifest( path,
                    manifest => manifest[ "Citations" ]![ "Bibliography" ]!.AsObject().Remove( "AdditionalItems" ) ) );
                Check( older.Citations.Bibliography is { AdditionalItems.IsEmpty: true, Placement: BibliographyPlacement.EndOfBook },
                    "A bibliography from an older project did not default to zero extra records" );
                var bibliography = SettingsBibliography( session, settings );
                Check( bibliography.Entries.Select( entry => entry.ItemId ).ToHashSet( StringComparer.Ordinal )
                    .SetEquals( library.Items.Select( item => CslItemData.IdOf( item.Key ) ) ) && bibliography.Entries.Length == 3,
                    "The cited record was duplicated or the selected uncited record was omitted" );
                var path = await session.PlaceBibliographyAsync( bibliography, settings.Placement );
                var revision = session.Project.After!;
                Check( CitationRefresh.Prepare( session.Project.Citations, revision ).Changes.IsEmpty,
                    "Refresh did not preserve the generated bibliography with the same settings" );

                var available = session.Project.Citations;
                session.ChangeCitations( available, available with
                {
                    Occurrences = [],
                    Bibliography = settings with
                    {
                        AdditionalItems = [ uncited ]
                    }
                } );
                var noCitations = SettingsBibliography( session, settings );
                Check( noCitations.Entries.Single().ItemId == CslItemData.IdOf( uncited ), "The selected record could not render by itself" );
                var refresh = CitationRefresh.Prepare( session.Project.Citations, revision );
                await session.RefreshCitationsAsync( refresh );
                var refreshed = session.Project.After!.GetDocumentSource( path );
                Check( refreshed.Contains( "Necitirani rukopis", StringComparison.Ordinal ) && !refreshed.Contains( "Tipografija &amp;", StringComparison.Ordinal ),
                    "Refresh did not remove entries outside the current scope" );
            } );

        // Issue #393 (CSL output over actual document citation scope, not all library items; correct order/deduplication; stable
        // entry IDs; valid XHTML; multi-file and non-Latin citations): the generated section must list each cited record once in
        // the style's order, leave uncited records and lost anchors out, escape data text and keep its entry IDs on regeneration.
        await Test( "The generated bibliography lists each cited record once in the style's order as one safe XHTML section with stable entry IDs",
            async () =>
            {
                var ( session, library, _ ) = await BibliographySession();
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
                // Issue #393: the inserted EPUB text must separate a numeric label from its entry without CSL CSS.
                Check( regenerated.Text.Contains( "</span> <span class=\"csl-right-inline\">", StringComparison.Ordinal ) );
                await revision.ReplaceDocumentSourceAsync( "b.xhtml", inserted.Text );
                var exported = await Book.LoadBytesAsync( "bibliography.epub", await revision.ExportBytesAsync() );
                Check( exported.GetDocumentSource( "b.xhtml" ).Contains( "role=\"doc-bibliography\"", StringComparison.Ordinal ) && BibliographyGeneration.GeneratedIn( exported ) == "b.xhtml",
                    "The exported EPUB did not keep the generated bibliography" );
            } );

        // Issue #687 ("verify ... locale consistency"), transferred from the #388 open point "without a saved locale, the bibliography
        // uses the style default while citations follow the inherited language": without a saved locale the bibliography renders in the
        // language of the body of its document, else the book's, as a citation takes the language at its place, so a Serbian document
        // gets Serbian bibliography terms from an en-US style. A refresh right after insertion plans no change, one inserted under the
        // old rule (the style default) is moved to that language, and a saved locale still decides both.
        await Test( "Without a saved locale a bibliography renders in the language of its document, as its citations do, and a saved locale still decides",
            async () =>
            {
                var ( session, style, book, written ) = await ApaBibliographySession();
                const string path = BibliographyDocument;
                var source = written.Replace( "<html ", "<html lang=\"sr-Latn-RS\" xml:lang=\"sr-Latn-RS\" ", StringComparison.Ordinal );
                await book.ReplaceDocumentSourceAsync( path, source );
                var holder = SourceXml.Read( source ).ToArray();
                var language = BibliographyGeneration.Language( style, book, holder );
                var citation = style.LanguageAt( holder.First( element => element.Local == "p" ).Effective );
                Check( language == "sr-Latn-RS" && citation == language && style.LanguageAt( null ) != language,
                    $"The bibliography language {language} is not its citations' {citation}" );

                var scope = CitationScope.Collect( session.Project.Citations, book );
                var serbian = BibliographyGeneration.Prepare( scope, style, "Literatura", language: language );
                var english = BibliographyGeneration.Prepare( scope, style, "Literatura" );
                Check( serbian.Language == "sr-Latn-RS" && english.Language == style.LanguageAt( null ),
                    $"The bibliography did not take the document's language: {serbian.Language} / {english.Language}" );
                await book.ReplaceDocumentSourceAsync( path, BibliographyGeneration.InsertAtEnd( source, serbian ).Text );
                Check( CitationRefresh.Prepare( session.Project.Citations, book ).Changes.IsEmpty, "A refresh right after insertion changed the bibliography" );

                await book.ReplaceDocumentSourceAsync( path, BibliographyGeneration.InsertAtEnd( source, english ).Text );
                var moved = CitationRefresh.Prepare( session.Project.Citations, book ).Changes;
                Check( moved.Any( change => change is { Target: CitationRefreshTarget.BibliographyLanguage, After: "sr-Latn-RS" } ),
                    "A bibliography in the style's default language was not moved to its document's language" );

                var saved = BundledStyle( ApaStyleId, "en-US" );
                UseProjectStyle( session, saved );
                Check( BibliographyGeneration.Language( saved, book, holder ) == "en-US" && CitationRefresh.Prepare( session.Project.Citations, book ).Changes
                           .All( change => change.Target != CitationRefreshTarget.BibliographyLanguage ),
                    "A saved locale did not decide the bibliography language" );
            } );

        // Issue #393 (valid XHTML and stable entry IDs): actual IDs, including character references, are reserved; comments
        // never reserve IDs. Repeated generation keeps those assignments, and a malformed generated body is not overwritten.
        await Test( "Bibliography reserves decoded XHTML IDs and keeps its IDs on refresh",
            async () =>
            {
                var ( session, style, book, source ) = await ApaBibliographySession();
                const string path = BibliographyDocument;
                var bibliography = BibliographyGeneration.Prepare( CitationScope.Collect( session.Project.Citations, book ), style, "Literatura" );
                var ids = EntryIds( BibliographyGeneration.InsertAtEnd( source, bibliography ).Text );
                var declared = $"<p id='&#98;{ids[ 0 ][ 1 .. ]}'>Existing anchor</p><!-- id='{ids[ 1 ]}' -->";
                var bodyEnd = source.IndexOf( "</body>", StringComparison.Ordinal );
                var inserted = BibliographyGeneration.InsertAtEnd( source.Insert( bodyEnd, declared ), bibliography );
                var first = ids[ 0 ] + "-2";
                SameTexts( EntryIds( inserted.Text ), first, ids[ 1 ] );
                Check( inserted.Text.Contains( declared, StringComparison.Ordinal ), "Generating a bibliography rewrote the existing anchor" );
                await book.ReplaceDocumentSourceAsync( path, inserted.Text );
                Check( CitationRefresh.Prepare( session.Project.Citations, book ).Changes.IsEmpty,
                    "Refreshing an unchanged bibliography changed its assigned IDs" );

                var linked = inserted.Text.Replace( declared, $"<p><a href='#{first}'>See the entry</a></p>", StringComparison.Ordinal );
                await book.ReplaceDocumentSourceAsync( path, linked );
                Check( CitationRefresh.Prepare( session.Project.Citations, book ).Changes.IsEmpty,
                    "Removing an old ID collision made refresh change the linked bibliography entry ID" );

                var duplicate = inserted.Text.Replace( $"id=\"{ids[ 1 ]}\"", $"id=\"{first}\"", StringComparison.Ordinal );
                await book.ReplaceDocumentSourceAsync( path, duplicate );
                var refused = CitationRefresh.Prepare( session.Project.Citations, book );
                Check( refused.Changes.IsEmpty && refused.Kept.Any( item => item.Reason == CitationRefreshKeptReason.BibliographyEdited ),
                    "Refresh attempted to replace an existing bibliography with duplicate entry IDs" );
            } );

        // Issue #393 (valid XHTML; insert as a validated atomic undoable transaction): BookProof writes the generated section's
        // classes and its generated marker itself, so applying an inserted bibliography under the default validation profile must
        // not be refused as unapproved markup; the same names written by hand outside a generated bibliography stay unapproved.
        await Test( "An inserted bibliography applies under the default profile, while its vocabulary outside a generated bibliography stays unapproved",
            async () =>
            {
                var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, "<p>Claim.</p>" ) );
                UseProjectStyle( session, BundledStyle( IeeeStyleId ) );
                var keys = RecordKeys( session );
                const string marker = "Claim";
                var caret = buffer.Draft.IndexOf( marker, StringComparison.Ordinal ) + marker.Length;
                await InsertCitation( session, buffer, caret, caret, [ new CitationItem( keys[ 0 ] ) ] );
                Check( session.Project.Profile.AllowedClasses.SetEquals( new ValidationProfile().AllowedClasses ) && !session.Project.Profile.AllowInlineStyles, "The session does not use the default profile" );

                await InsertRefreshBibliography( session, buffer );
                var applied = session.Project.After!;
                Check( BibliographyGeneration.GeneratedIn( applied ) is not null && applied.GetDocumentSource( InsertionChapter ).Contains( BibliographySemantics.LeftMarginClass, StringComparison.Ordinal ),
                    "The IEEE bibliography with its CSL display classes was not applied" );
                Check( !Inspector.Inspect( applied, session.Project.Profile ).Any( row => row.Name is UnapprovedClassFinding or UnapprovedAttributeFinding ),
                    "The generated bibliography's own markup was reported as unapproved" );

                var handwritten = await Html( $"<p class=\"{BibliographySemantics.EntryClass}\">Entry</p><div {MarkupAttributes.DataBookproofGenerated}=\"{BibliographySemantics.Generated}\">Not a section</div>" );
                var findings = Inspector.Inspect( handwritten, new ValidationProfile() );
                Check( findings.Any( row => row is { Name: UnapprovedClassFinding, Value: "." + BibliographySemantics.EntryClass } ) &&
                       findings.Any( row => row is { Name: UnapprovedAttributeFinding, Value: MarkupAttributes.DataBookproofGenerated } ),
                    "Bibliography vocabulary outside a generated bibliography section was approved" );
            } );

        // Issue #393 (valid XHTML under the default profile): imported CSL can format entries with fixed inline
        // declarations. Applying the generated section must work while authored styles remain subject to validation.
        await Test( "An imported CSL bibliography keeps its inline formatting under the default profile",
            async () =>
            {
                var ( session, buffer, originalPreserved ) = await CitationInsertionSession( ( InsertionChapter, "<p>Claim.</p>" ) );
                var style = CslStyleSource( "<text variable='title'/>", """
                    <bibliography><layout><text variable="title" font-variant="small-caps" text-decoration="underline"/></layout></bibliography>
                    """ );
                var imported = CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( style ) );
                UseProjectStyle( session, new( imported, null ) );
                await CiteAfter( session, buffer, "Claim", RecordKeys( session )[ 0 ] );
                var history = session.HistoryCount;
                await InsertRefreshBibliography( session, buffer );
                var revision = session.Project.After!;
                var source = revision.GetDocumentSource( InsertionChapter );
                Check( source.Contains( "<span style=\"font-variant:small-caps\">", StringComparison.Ordinal ) &&
                       source.Contains( "<span style=\"text-decoration:underline\">", StringComparison.Ordinal ) &&
                       session.HistoryCount == history + 1 && originalPreserved(),
                    "Applying the bibliography lost its formatting, changed the original or split the undo step" );
                Check( Inspector.Inspect( revision, session.Project.Profile ).All( row => row.Name != InlineStyleFinding ),
                    "The generated CSL formatting is still reported as an inline style" );

                var authored = await Html( """
                    <p><span style="font-variant:small-caps">Outside the bibliography</span></p>
                    <section data-bookproof-generated="bibliography"><p><span style="text-decoration:underline;color:red">Additional declaration</span></p></section>
                    """ );
                var refused = Inspector.Inspect( authored, new ValidationProfile() ).Where( row => row.Name == InlineStyleFinding ).Select( row => row.Value );
                SameTexts( refused.ToArray(), "font-variant:small-caps", "text-decoration:underline;color:red" );
            } );

        // Issue #393 (preserve authored content): comments, markers on paragraphs and a class joined by a nonbreaking
        // space do not own a generated bibliography.
        await Test( "Bibliography detection ignores comments and markers on elements other than the generated section",
            async () =>
            {
                var ( session, library, _ ) = await BibliographySession();
                var book = session.Project.After!;
                var scope = CitationScope.Collect( library, book );
                var bibliography = BibliographyGeneration.Prepare( scope, BundledStyle( ApaStyleId ), "Literatura" );
                const string authored = """
                    <!-- <section data-bookproof-generated="bibliography">Example marker</section> -->
                    <p data-bookproof-generated="bibliography">Author's note</p>
                    <div class="bibliography&#160;bookproof-generated-bibliography">An authored class</div>
                    """;
                const string path = "a.xhtml";
                var source = book.GetDocumentSource( path ).Replace( "</body>", authored + "</body>", StringComparison.Ordinal );
                await book.ReplaceDocumentSourceAsync( path, source );
                Check( BibliographyGeneration.GeneratedIn( book ) is null );
                var inserted = BibliographyGeneration.InsertAtEnd( source, bibliography );
                Check( inserted.Text.Contains( authored, StringComparison.Ordinal ), "The inserted section changed the authored content" );
                await book.ReplaceDocumentSourceAsync( path, inserted.Text );
                Check( BibliographyGeneration.GeneratedIn( book ) == path );

                // Issue #393: a cancelled bibliography preview must stop scanning without touching the chapter.
                var beforeScan = book.GetDocumentSource( path );
                Check( Throws<OperationCanceledException>( () => BibliographyGeneration.GeneratedIn( book, new( true ) ) ) &&
                    book.GetDocumentSource( path ) == beforeScan, "A cancelled scan returned a bibliography or changed its source" );

                const string legacy = """<div class="bibliography&#x9;bookproof-generated-bibliography">Generated</div>""";
                await book.ReplaceDocumentSourceAsync( path, source.Replace( "</body>", legacy + "</body>", StringComparison.Ordinal ) );
                Check( BibliographyGeneration.GeneratedIn( book ) == path, "A legacy marker separated by a tab was not recognized" );
            } );

        // Issue #393 (no citations, unresolved record, repeated generation/idempotence; preserve manually authored bibliography;
        // read-only Original refused; original EPUB bytes unchanged): every refusal must leave the book as it was.
        await Test( "Bibliography generation refuses no citations, a style without a bibliography, empty entries, a bad heading or caret and a second generated bibliography",
            async () =>
            {
                var ( session, library, original ) = await BibliographySession();
                var revision = session.Project.After!;
                var bytes = ResourceBytes( revision );
                var scope = CitationScope.Collect( library, revision );
                var apa = BundledStyle( ApaStyleId );
                BibliographyRefused( () => BibliographyGeneration.Prepare( CitationScope.Collect( library with
                {
                    Occurrences = []
                }, revision ), apa, "Literatura" ), ReferenceUiText.BibliographyHasNoCitations );
                BibliographyRefused( () => BibliographyGeneration.Prepare( scope, apa, " " ), ErrorText.Format( ErrorText.BibliographyHeadingInvalid, BibliographyGeneration.MaximumHeadingLength ) );
                BibliographyRefused( () => BibliographyGeneration.Prepare( scope, apa, new string( 'L', BibliographyGeneration.MaximumHeadingLength + 1 ) ),
                    ErrorText.Format( ErrorText.BibliographyHeadingInvalid, BibliographyGeneration.MaximumHeadingLength ) );
                // Issue #393 (valid XHTML): refuse invalid characters before rendering, and escape plain text while keeping supplementary Unicode.
                BibliographyRefused( () => BibliographyGeneration.Prepare( scope, apa, "Sources\u0001" ), ErrorText.BibliographyHeadingInvalidCharacters );
                var plainHeading = BibliographyGeneration.Prepare( scope, apa, "  Извори < & \U0001F4DA  " );
                var withHeading = BibliographyGeneration.InsertAtEnd( revision.GetDocumentSource( "a.xhtml" ), plainHeading ).Text;
                Check( withHeading.Contains( "<h2>Извори &lt; &amp; \U0001F4DA</h2>", StringComparison.Ordinal ) );
                // Issue #393 (preview, heading choice and CSL order): confirming a new heading keeps the exact rendered result.
                var renamed = plainHeading.WithHeading( "  Literatura  " );
                Check( renamed.Heading == "Literatura" && renamed.Entries == plainHeading.Entries && renamed.Findings == plainHeading.Findings );
                BibliographyRefused( () => plainHeading.WithHeading( "Sources\u0001" ), ErrorText.BibliographyHeadingInvalidCharacters );
                var citationOnly = CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( CslStyleSource( "<text variable='title'/>" ) ) );
                BibliographyRefused( () => BibliographyGeneration.Prepare( scope, new( citationOnly, null ), "Literatura" ),
                    ErrorText.Format( ReferenceUiText.BibliographyStyleHasNone, citationOnly.Title ) );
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
                BibliographyRefused( () => BibliographyGeneration.Prepare( documents, BundledStyle( ChicagoNotesStyleId ), "Literatura" ), ReferenceUiText.BibliographyIsEmpty );

                var bibliography = BibliographyGeneration.Prepare( scope, apa, "Literatura" );
                var source = revision.GetDocumentSource( "a.xhtml" );
                var paragraph = source.IndexOf( "Prvo", StringComparison.Ordinal );
                BibliographyRefused( () => BibliographyGeneration.Insert( source, paragraph, paragraph + 4, bibliography ), ReferenceUiText.BibliographyNeedsCaret );
                const string heading = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>H</title></head><body><h1 id='bibliography'>Naslov</h1><ul><li>Stavka</li></ul></body></html>";
                var inHeading = heading.IndexOf( "Naslov", StringComparison.Ordinal ) + 2;
                BibliographyRefused( () => BibliographyGeneration.Insert( heading, inHeading, inHeading, bibliography ), ReferenceUiText.BibliographyBelongsBetweenBlocks );
                var inList = heading.IndexOf( "Stavka", StringComparison.Ordinal );
                BibliographyRefused( () => BibliographyGeneration.Insert( heading, inList, inList, bibliography ), ReferenceUiText.BibliographyBelongsBetweenBlocks );
                const string prefixed = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head><h:title>P</h:title></h:head><h:body><h:p>Tekst</h:p></h:body></h:html>";
                var inPrefixed = prefixed.IndexOf( "<h:p>", StringComparison.Ordinal );
                BibliographyRefused( () => BibliographyGeneration.Insert( prefixed, inPrefixed, inPrefixed, bibliography ), ReferenceUiText.BibliographyNeedsDefaultNamespace );

                // A manually written element with the section's ID keeps it; the generated section takes the next free ID.
                var bodyEnd = heading.IndexOf( "</body>", StringComparison.Ordinal );
                var beside = BibliographyGeneration.Insert( heading, bodyEnd, bodyEnd, bibliography ).Text;
                Check( beside.Contains( "<h1 id='bibliography'>Naslov</h1>", StringComparison.Ordinal ) && beside.Contains( "<section id=\"bibliography-2\"", StringComparison.Ordinal ),
                    "The generated section reused or replaced an existing ID" );
                var caret = source.IndexOf( "Prvo", StringComparison.Ordinal );
                var inserted = BibliographyGeneration.Insert( source, caret, caret, bibliography );
                var sectionStart = inserted.Text.IndexOf( "<section", StringComparison.Ordinal );
                Check( sectionStart >= 0 && sectionStart < inserted.Text.IndexOf( "<p id='a1'>", StringComparison.Ordinal ), "A caret at a paragraph's start did not place the section before it" );
                BibliographyRefused( () => BibliographyGeneration.Insert( inserted.Text, 0, 0, bibliography ), ReferenceUiText.BibliographyAlreadyInDocument );
                Check( BibliographyGeneration.GeneratedIn( revision ) is null, "A book without a generated bibliography reported one" );

                Check( SameResources( revision, bytes ) && session.Project.Before!.OriginalContent.SequenceEqual( original ), "Preparing or refusing a bibliography changed a book" );
            } );
    }

    private static string[] EntryIds( string source ) => [ .. BibliographyEntryId().Matches( source ).Select( match => match.Groups[ 1 ].Value ) ];

    [ GeneratedRegex( "<p id=\"(bib-[0-9a-f]+(?:-[0-9]+)?)\" class=\"csl-entry\">" ) ]
    private static partial Regex BibliographyEntryId();
}
