using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    private const string SettingsHeading = "Izvori & dela";
    /// <summary>The APA refresh session with one generated citation of the first record in the first chapter.</summary>
    private static async Task<( EditingSession Session, SourceBuffer Buffer, Func<bool> OriginalPreserved )> BibliographySettingsSession( string later = "<p>Later claim.</p>", string laterPath = RefreshLater )
    {
        var ( session, buffer, originalPreserved ) = await CitationInsertionSession( ( InsertionChapter, "<p id='a'>First claim.</p>" ), ( laterPath, later ) );
        UseProjectStyle( session, BundledStyle( ApaStyleId ) );
        await CiteAfter( session, buffer, "First", RecordKeys( session )[ 0 ] );
        return ( session, buffer, originalPreserved );
    }

    private static void SaveBibliographySettings( EditingSession session, BibliographySettings settings ) => session.ChangeCitations( session.Project.Citations, session.Project.Citations with
    {
        Bibliography = settings
    } );
    /// <summary>The bibliography of the session's cited records in its project style, with the settings' heading and level.</summary>
    private static GeneratedBibliography SettingsBibliography( EditingSession session, BibliographySettings settings )
    {
        var library = session.Project.Citations;
        return BibliographyGeneration.Prepare( CitationScope.Collect( library, session.Project.After!, ct: TestContext.Current.CancellationToken ),
            CitationStyles.Choice( library, ct: TestContext.Current.CancellationToken ),
            settings.Heading,
            settings.HeadingLevel,
            ct: TestContext.Current.CancellationToken );
    }

    /// <summary>A session with a work explicitly included in a standalone bibliography and no generated citation required.</summary>
    private static ( EditingSession Session, GeneratedBibliography Bibliography ) StandaloneBibliography( Book book )
    {
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var records = InsertionRecords();
        var settings = new BibliographySettings( SettingsHeading, Placement: BibliographyPlacement.OwnDocument )
        {
            AdditionalItems = [ records.Items[ 0 ].Key ]
        };
        session.ChangeCitations( session.Project.Citations, records with
        {
            Bibliography = settings
        } );
        return ( session, SettingsBibliography( session, settings ) );
    }

    // Issue #392 (bibliography options as supported; persist project settings as document-owned settings; mutations are validated
    // atomic undoable transactions; offline reopen): the heading, its level and the placement live in the project's citation
    // library beside the style, are validated, save as one Undo step that keeps drafts, and come back after reopening the project.
    [ Fact( DisplayName = "Bibliography settings save the heading, level and placement in the project as one Undo step, are validated and survive a reopen" ) ]
    public async Task SavedSettings()
    {
        var ( session, buffer, _ ) = await BibliographySettingsSession();
        var ( history, library ) = ( session.HistoryCount, session.Project.Citations );
        Assert.True( library.Bibliography is null, "A new project already has bibliography settings" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "claim.", "claim!", StringComparison.Ordinal ) );
        var draft = buffer.Draft;
        Assert.True( buffer.Modified, "The test draft did not change the document" );
        var settings = new BibliographySettings( SettingsHeading, 3, BibliographyPlacement.OwnDocument );
        SaveBibliographySettings( session, settings );
        Assert.True( session.Project.Citations.Bibliography == settings
            && session.Project.Citations.Occurrences.SequenceEqual( library.Occurrences )
            && session.HistoryCount == history + 1
            && buffer.Draft == draft, "Saving the settings was not one Undo step that kept the library and the draft" );
        var reopened = await SavedAndReopened( session.Project );
        Assert.True( reopened.Citations.Bibliography == settings && reopened.Citations.Style == library.Style, "The settings did not survive a reopen" );
        BibliographySettings[] invalid = [ settings with
        {
            Heading = " "
        },
            settings with
        {
            Heading = new string ( 'L', BibliographyGeneration.MaximumHeadingLength + 1 )
        },
        // Issues #392 and #393: saved heading options must remain safe to use in generated XHTML.
        settings with
        {
            Heading = "Sources\u0001"
        },
            settings with
        {
            HeadingLevel = BibliographySettings.MinimumHeadingLevel - 1
        },
            settings with
        {
            HeadingLevel = BibliographySettings.MaximumHeadingLevel + 1
        },
            settings with
        {
            Placement = 0
        }

        ];
        foreach ( var setting in invalid )
        {
            BibliographyRefused( () => SaveBibliographySettings( session, setting ), ErrorText.InvalidCitationLibrary );
        }

        Assert.True( session.Project.Citations.Bibliography == settings, "Refused settings replaced the saved ones" );
        buffer.Discard();
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.Bibliography is null, "Undo did not restore the default settings" );
    }

    // Issue #392 (bibliography options as supported; valid XHTML): the saved heading level becomes the generated section's heading
    // element, and a level outside h1–h6 is refused before anything is rendered.
    [ Fact( DisplayName = "A generated bibliography writes its heading at the saved level and refuses a level outside h1 to h6" ) ]
    public async Task GeneratedHeading()
    {
        var ( session, buffer, _ ) = await BibliographySettingsSession();
        var bibliography = SettingsBibliography( session, new( SettingsHeading, 4 ) );
        var caret = buffer.Draft.IndexOf( "</body>", StringComparison.Ordinal );
        var inserted = BibliographyGeneration.Insert( buffer.Draft, caret, caret, bibliography, ct: TestContext.Current.CancellationToken ).Text;
        Assert.True( bibliography.HeadingLevel == 4
            && inserted.Contains( "<h4>Izvori &amp; dela</h4>", StringComparison.Ordinal )
            && !inserted.Contains( "<h2>", StringComparison.Ordinal ), "The section's heading was not written at the saved level: " + inserted );
        var scope = CitationScope.Collect( session.Project.Citations, session.Project.After!, ct: TestContext.Current.CancellationToken );
        foreach ( var level in new[] { 0, 7 }

        )
        {
            try
            {
                BibliographyGeneration.Prepare( scope, CitationStyles.Choice( session.Project.Citations, ct: TestContext.Current.CancellationToken ), SettingsHeading, level, ct: TestContext.Current.CancellationToken );
                Assert.Fail( $"Heading level {level} was accepted" );
            }
            catch ( ArgumentOutOfRangeException )
            {
            }
        }
    }

    // Issue #392 (bibliography placement settings; commits as one undoable operation; preserve original bytes and drafts): at the
    // end of the book the bibliography follows the last block of the last spine document as one Undo step, after a valid pending
    // draft of another document committed as its own checkpoint; the library is unchanged and a second bibliography is refused.
    [ Fact( DisplayName = "Bibliography placed at the end of the book follows the last spine document's last block as one Undo step and refuses a second one" ) ]
    public async Task EndPlacement()
    {
        var ( session, buffer, originalPreserved ) = await BibliographySettingsSession();
        var library = session.Project.Citations;
        var settings = new BibliographySettings( SettingsHeading, 3, BibliographyPlacement.EndOfBook );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "claim.", "claim!", StringComparison.Ordinal ) );
        var bibliography = SettingsBibliography( session, settings );
        var path = await session.PlaceBibliographyAsync( bibliography, settings.Placement, ct: TestContext.Current.CancellationToken );
        var later = session.Project.After!.GetDocumentSource( RefreshLater );
        Assert.True( path == RefreshLater
            && later.IndexOf( "<section id=\"bibliography\"", StringComparison.Ordinal ) > later.IndexOf( "Later claim.", StringComparison.Ordinal )
            && later.Contains( "<h3>Izvori &amp; dela</h3>", StringComparison.Ordinal )
            && later[ ( later.IndexOf( "</section>", StringComparison.Ordinal ) + "</section>".Length ) .. later.IndexOf( "</body>", StringComparison.Ordinal ) ].Trim().Length == 0,
            "The bibliography was not placed after the last block of the last spine document: " + later );
        Assert.True( session.Project.Citations.HasSameContent( library ), "Placing the bibliography changed the library" );
        Assert.True( originalPreserved(), "Placing the bibliography changed the original" );
        Assert.True( session.Project.After!.GetDocumentSource( InsertionChapter ).Contains( "claim!", StringComparison.Ordinal ), "Placing the bibliography lost the pending draft" );
        await RefreshRefused( () => session.PlaceBibliographyAsync( bibliography, settings.Placement, ct: TestContext.Current.CancellationToken ), ErrorText.Format( ReferenceUiText.BibliographyAlreadyGenerated, RefreshLater ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( BibliographyGeneration.GeneratedIn( session.Project.After!, TestContext.Current.CancellationToken ) is null
            && session.Project.After!.GetDocumentSource( InsertionChapter ).Contains( "claim!", StringComparison.Ordinal ),
            "One Undo did not remove only the placed bibliography" );
    }

    // Issue #392 (bibliography placement settings; commits as one undoable operation; valid XHTML; preserve unrelated resources): in
    // its own document the bibliography is a new spine document after the last one, titled with the heading and named so that it
    // does not replace an existing file. Issue #393: a missing manifest resource still reserves its normalized path.
    [ Fact( DisplayName = "Bibliography placed in its own document adds a free-named spine document after the last one, titled with its heading, undone in one step" ) ]
    public async Task SeparateDocument()
    {
        var ( session, _, originalPreserved ) = await BibliographySettingsSession( "<p>Existing file.</p>", "bibliography.xhtml" );
        var book = session.Project.After!;
        var existing = book.GetDocumentSource( "bibliography.xhtml" );
        var packagePath = book.PackagePath!;
        var package = XDocument.Parse( book.GetResourceSource( packagePath ) );
        var root = package.Root!;
        var ns = root.Name.Namespace;
        const string reservedName = "Bibliography%2D2.xhtml";
        root.Element( ns + "manifest" )!.Add( new XElement( ns + "item", new XAttribute( "id", "reserved-bibliography" ), new XAttribute( "href", reservedName ), new XAttribute( "media-type", "application/xhtml+xml" ) ) );
        book.Resources[ packagePath ] = [ .. Encoding.UTF8.GetBytes( package.ToString( SaveOptions.DisableFormatting ) ) ];
        var settings = new BibliographySettings( SettingsHeading, 1, BibliographyPlacement.OwnDocument );
        var path = await session.PlaceBibliographyAsync( SettingsBibliography( session, settings ), settings.Placement, ct: TestContext.Current.CancellationToken );
        var revision = session.Project.After!;
        var source = revision.GetDocumentSource( path );
        Assert.True( path == "bibliography-3.xhtml"
            && revision.Documents[ ^ 1 ].Path == path
            && revision.GetDocumentSource( "bibliography.xhtml" ) == existing, "The new document did not follow the last spine document under a free name" );
        var reserved = XDocument.Parse( revision.GetResourceSource( packagePath ) ).Descendants( ns + "item" ).Single( item => ( string? ) item.Attribute( "id" ) == "reserved-bibliography" );
        Assert.True( ( string? ) reserved.Attribute( "href" ) == reservedName
            && !revision.Resources.ContainsKey( "bibliography-2.xhtml" ), "Placing the bibliography populated or rewrote a missing manifest resource" );
        Assert.True( source.Contains( "<title>Izvori &amp; dela</title>", StringComparison.Ordinal )
            && source.Contains( "<h1>Izvori &amp; dela</h1>", StringComparison.Ordinal )
            && source.Contains( "role=\"doc-bibliography\"", StringComparison.Ordinal )
            && BibliographyGeneration.GeneratedIn( revision, TestContext.Current.CancellationToken ) == path
            && originalPreserved(),
            "The new document does not hold the titled bibliography alone: " + source );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.FindDocument( path ) is null
            && session.Project.After!.Documents.Count == 2, "Undo did not remove the new document" );
    }

    // Issue #393 (atomic manifest, spine and navigation updates): a new bibliography document is linked from the EPUB 3
    // table of contents without rewriting its existing labels or other lists. A table without a TOC list refuses the edit.
    [ Fact( DisplayName = "An own-document bibliography appends an EPUB 3 TOC entry and undoes the document and its link together" ) ]
    public async Task EpubNavigationAndUndo()
    {
        const string navPath = "front/contents.xhtml";
        var nav = HtmlChapter( """
                    <nav xmlns:epub="http://www.idpf.org/2007/ops" epub:type="toc"><ol><li id="kept"><a href="../book.xhtml"><em>Chapter</em></a></li></ol></nav>
                    <nav xmlns:epub="http://www.idpf.org/2007/ops" epub:type="landmarks"><ol><li><a href="../book.xhtml">Start</a></li></ol></nav>
                    """ );
        var book = await SpineBook( "contents.epub", [ ( "book.xhtml", HtmlChapter( "<p>Chapter text.</p>" ) ) ], ( navPath, nav, "nav" ) );
        var ( session, bibliography ) = StandaloneBibliography( book );
        var oldSource = book.GetDocumentSource( navPath );
        var path = await session.PlaceBibliographyAsync( bibliography, BibliographyPlacement.OwnDocument, ct: TestContext.Current.CancellationToken );
        var updated = session.Project.After!;
        Assert.True( TableOfContents.Read( updated ).Entries is [ { Label: "Chapter" }, { Label: SettingsHeading, Href: "../bibliography.xhtml", Depth: 0 } ]
            && updated.Documents[ ^ 1 ].Path == path,
            "The new document was not linked as the final top-level contents entry" );
        const string entry = "<li><a href=\"../bibliography.xhtml\">Izvori &amp; dela</a></li>";
        Assert.True( updated.GetDocumentSource( navPath ).Replace( entry, "", StringComparison.Ordinal ) == oldSource, "Adding the bibliography link rewrote the previous navigation markup" );
        var exported = await Book.LoadBytesAsync( "contents-export.epub", await updated.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( exported.Documents[ ^ 1 ].Path == path
            && TableOfContents.Read( exported ).Entries[ ^ 1 ].Href == "../bibliography.xhtml", "The exported EPUB did not keep the document and its contents link" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        var restored = session.Project.After!;
        Assert.True( !restored.Resources.ContainsKey( path )
            && restored.GetDocumentSource( navPath ) == oldSource, "Undo did not remove the generated document and its link together" );
        var noToc = oldSource.Replace( "epub:type=\"toc\"", "epub:type=\"page-list\"", StringComparison.Ordinal );
        await restored.ReplaceDocumentSourceAsync( navPath, noToc, ct: TestContext.Current.CancellationToken );
        await RefreshRefused( () => session.PlaceBibliographyAsync( bibliography, BibliographyPlacement.OwnDocument, ct: TestContext.Current.CancellationToken ), ErrorText.TheNavigationDocumentHasNoTableOfContents );
        Assert.True( !restored.Resources.ContainsKey( path )
            && restored.GetDocumentSource( navPath ) == noToc, "A book without a usable TOC was partly changed" );
    }

    // Issue #393: an EPUB 3 file can still declare a legacy NCX for older readers. Update both navigation resources
    // in the same edit. If the NCX cannot be updated, the staged navigation and new chapter must not be committed.
    [ Fact( DisplayName = "An EPUB 3 bibliography keeps its XHTML and NCX contents in sync and undoes them together" ) ]
    public async Task SynchronizedXhtmlAndNcx()
    {
        const string navPath = "nav.xhtml", ncxPath = "legacy/contents.ncx";
        const string ncx = """
                    <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1"><navMap>
                      <navPoint id="chapter" playOrder="1"><navLabel><text>Chapter</text></navLabel><content src="../book.xhtml"/></navPoint>
                    </navMap></ncx>
                    """;
        const string expectedEntry = """<navPoint id="bookproof-bibliography" playOrder="2"><navLabel><text>Izvori &amp; dela</text></navLabel><content src="../bibliography.xhtml"/></navPoint>""";
        var nav = HtmlChapter( """<nav xmlns:epub="http://www.idpf.org/2007/ops" epub:type="toc"><ol><li><a href="book.xhtml">Chapter</a></li></ol></nav>""" );
        var book = await WithNcx( ncx );
        var ( session, bibliography ) = StandaloneBibliography( book );
        var path = await session.PlaceBibliographyAsync( bibliography, BibliographyPlacement.OwnDocument, ct: TestContext.Current.CancellationToken );
        var exported = await Book.LoadBytesAsync( "hybrid-export.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        var expectedNcx = ncx.Replace( "</navMap>", expectedEntry + "</navMap>", StringComparison.Ordinal );
        Assert.True( exported.GetResourceSource( ncxPath ) == expectedNcx, "Export lost the NCX link or rewrote its earlier entries" );
        var targets = TableOfContents.Read( exported ).Entries.Select( entry => entry.Href );
        Assert.True( targets.SequenceEqual( [ "book.xhtml", path ] )
            && exported.FindDocument( path ) is not null, "The EPUB 3 contents did not link to both exported chapters" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        var restored = session.Project.After!;
        Assert.True( restored.GetResourceSource( ncxPath ) == ncx
            && restored.GetDocumentSource( navPath ) == nav
            && !restored.Resources.ContainsKey( path ), "Undo did not remove both navigation links along with the bibliography" );
        const string unavailable = """<ncx xmlns="http://www.daisy.org/z3986/2005/ncx/"/>""";
        var ( refused, preview ) = StandaloneBibliography( await WithNcx( unavailable ) );
        await RefreshRefused( () => refused.PlaceBibliographyAsync( preview, BibliographyPlacement.OwnDocument, ct: TestContext.Current.CancellationToken ), ErrorText.BibliographyNeedsNcxNavigationMap );
        var untouched = refused.Project.After!;
        Assert.True( !untouched.Resources.ContainsKey( path )
            && untouched.GetDocumentSource( navPath ) == nav
            && untouched.GetResourceSource( ncxPath ) == unavailable, "The failed NCX update committed a bibliography or changed the XHTML contents" );
        return;
        Task<Book> WithNcx( string contents ) => EpubBook( "hybrid.epub", "package.opf", new Dictionary<string, string>
        {
            [ "package.opf" ] = """
                        <package xmlns="http://www.idpf.org/2007/opf" version="3.0">
                          <metadata/>
                          <manifest>
                            <item id="chapter" href="book.xhtml" media-type="application/xhtml+xml"/>
                            <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>
                            <item id="ncx" href="legacy/contents.ncx" media-type="application/x-dtbncx+xml"/>
                          </manifest>
                          <spine toc="ncx"><itemref idref="chapter"/></spine>
                        </package>
                        """,
            [ "book.xhtml" ] = HtmlChapter( "<p>Chapter text.</p>" ),
            [ navPath ] = nav,
            [ ncxPath ] = contents
        } );
    }

    // Issue #393 (atomic manifest, spine and navigation updates): older books keep an NCX. The appended entry shares
    // its ordering with page targets and chooses an unused ID without editing any previous point or list.
    // Its generated XHTML container must use the EPUB 2 vocabulary and remain available to Refresh.
    [ Fact( DisplayName = "An own-document bibliography appends a legacy NCX point with a unique id and play order" ) ]
    public async Task LegacyNcxIdentity()
    {
        const string ncxPath = "front/contents.ncx";
        const string ncx = """
                    <n:ncx xmlns:n="http://www.daisy.org/z3986/2005/ncx/">
                      <n:navMap><n:navPoint id="bookproof-bibliography" playOrder="2"><n:navLabel><n:text>Chapter</n:text></n:navLabel><n:content src="../book.xhtml"/></n:navPoint></n:navMap>
                      <n:pageList><n:pageTarget id="page" playOrder="11"><n:navLabel><n:text>1</n:text></n:navLabel><n:content src="../book.xhtml#one"/></n:pageTarget></n:pageList>
                    </n:ncx>
                    """;
        var book = await EpubBook( "contents-epub2.epub", "package.opf", new Dictionary<string, string>
        {
            [ "package.opf" ] = """
                        <package xmlns="http://www.idpf.org/2007/opf" version="2.0">
                          <metadata/>
                          <manifest>
                            <item id="chapter" href="book.xhtml" media-type="application/xhtml+xml"/>
                            <item id="contents" href="front/contents.ncx" media-type="application/x-dtbncx+xml"/>
                          </manifest>
                          <spine toc="contents"><itemref idref="chapter"/></spine>
                        </package>
                        """,
            [ "book.xhtml" ] = HtmlChapter( "<p id='one'>Chapter.</p>" ),
            [ ncxPath ] = ncx
        } );
        var ( session, bibliography ) = StandaloneBibliography( book );
        var path = await session.PlaceBibliographyAsync( bibliography, BibliographyPlacement.OwnDocument, ct: TestContext.Current.CancellationToken );
        var revised = session.Project.After!;
        const string addition = """<n:navPoint id="bookproof-bibliography-2" playOrder="12"><n:navLabel><n:text>Izvori &amp; dela</n:text></n:navLabel><n:content src="../bibliography.xhtml"/></n:navPoint>""";
        var expected = ncx.Replace( "</n:navMap>", addition + "</n:navMap>", StringComparison.Ordinal );
        Assert.True( revised.GetResourceSource( ncxPath ) == expected
            && revised.Documents[ ^ 1 ].Path == path, "NCX placement changed existing entries, reused a point ID, or lost the new spine document" );
        var exported = await Book.LoadBytesAsync( "legacy-export.epub", await revised.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( exported.GetResourceSource( ncxPath ) == expected
            && exported.FindDocument( path ) is not null, "The exported EPUB lost the NCX link or new document" );
        var container = XDocument.Parse( exported.GetDocumentSource( path ) ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "bibliography" );
        Assert.True( container.Name == XName.Get( "div", "http://www.w3.org/1999/xhtml" )
            && container.Attribute( XNamespace.Xml + "lang" ) is not null
            && container.Attribute( "role" ) is null
            && container.Attribute( "data-bookproof-generated" ) is null
            && BibliographyGeneration.GeneratedIn( exported, TestContext.Current.CancellationToken ) == path
            && PassesEpub2Inspection( exported, path ),
            "The generated chapter was not recognized as an EPUB 2 bibliography" );
        var recheck = CitationRefresh.Prepare( session.Project.Citations, exported, ct: TestContext.Current.CancellationToken );
        Assert.True( recheck.Changes.IsEmpty && recheck.Kept.IsEmpty, "Refresh did not recognize the EPUB 2 bibliography markup" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetResourceSource( ncxPath ) == ncx
            && !session.Project.After.Resources.ContainsKey( path ), "Undo did not restore the NCX and remove the bibliography document together" );
        // Issue #393: both placements in an existing EPUB 2 chapter must use the same vocabulary as an own document.
        await session.PlaceBibliographyAsync( bibliography, BibliographyPlacement.EndOfBook, ct: TestContext.Current.CancellationToken );
        CheckChapterPlacement();
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        var chapter = session.Open( BookSide.Revision, "book.xhtml" );
        var caret = chapter.Draft.IndexOf( "</body>", StringComparison.Ordinal );
        var inserted = BibliographyGeneration.Insert( session.Project.After!, chapter.Draft, caret, caret, bibliography, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( chapter, inserted.Text );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        CheckChapterPlacement();
        return;
        void CheckChapterPlacement()
        {
            var updated = session.Project.After!;
            Assert.True( BibliographyGeneration.GeneratedIn( updated ) == "book.xhtml"
                && updated.GetResourceSource( ncxPath ) == ncx
                && PassesEpub2Inspection( updated, "book.xhtml" ), "In-chapter placement was not an EPUB 2 bibliography or changed the NCX" );
        }

        static bool PassesEpub2Inspection( Book revision, string target ) => Inspector.Inspect( revision, new ValidationProfile
        {
            Ruleset = EpubRuleset.Epub2
        }, cancellationToken: TestContext.Current.CancellationToken ).All( finding => finding.Location != target
            || finding.Name is not ( "EPUB package version" or "EPUB navigation" or "EPUB content compatibility" ) );
    }

    // Issue #392 (bibliography heading settings; preview affected generated content; preserve manually authored text): Refresh
    // writes the saved heading text and level into the generated bibliography, changes nothing without saved settings, finds
    // nothing on a second run, and keeps a heading that holds markup the author wrote, reporting it.
    [ Fact( DisplayName = "Refresh writes the saved heading and level into the generated bibliography and keeps a heading the author marked up" ) ]
    public async Task RefreshedHeading()
    {
        var ( session, buffer, _ ) = await BibliographySettingsSession();
        await InsertRefreshBibliography( session, buffer );
        Assert.True( !CitationRefresh.Prepare( session.Project.Citations, session.Project.After!, ct: TestContext.Current.CancellationToken ).Changes.Any( change => change.Target == CitationRefreshTarget.BibliographyHeading ),
            "Refresh changed the heading without saved settings" );
        SaveBibliographySettings( session, new( SettingsHeading, 3 ) );
        var plan = CitationRefresh.Prepare( session.Project.Citations, session.Project.After!, ct: TestContext.Current.CancellationToken );
        Assert.True( plan.Changes.Single( change => change.Target == CitationRefreshTarget.BibliographyHeading ) == new CitationRefreshChange( CitationRefreshTarget.BibliographyHeading, InsertionChapter, "bibliography", 0, "h2 · Literatura", "h3 · " + SettingsHeading ), "The heading change was not previewed" );
        await session.RefreshCitationsAsync( plan, ct: TestContext.Current.CancellationToken );
        var refreshed = session.Project.After!.GetDocumentSource( InsertionChapter );
        Assert.True( refreshed.Contains( "<h3>Izvori &amp; dela</h3>", StringComparison.Ordinal )
            && !refreshed.Contains( "Literatura", StringComparison.Ordinal ), "Refresh did not write the saved heading: " + refreshed );
        Assert.True( CitationRefresh.Prepare( session.Project.Citations, session.Project.After!, ct: TestContext.Current.CancellationToken ).Changes.IsEmpty, "A second refresh found changes after the first" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "<h3>Izvori &amp; dela</h3>", "<h3><em>Izvori</em> i dela</h3>", StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var kept = CitationRefresh.Prepare( session.Project.Citations, session.Project.After!, ct: TestContext.Current.CancellationToken );
        Assert.True( kept.Kept.Single() == new CitationRefreshKept( CitationRefreshKeptReason.HeadingEdited, InsertionChapter, "bibliography", "Izvori i dela", SettingsHeading )
            && kept.Changes.IsEmpty, "A marked-up heading was not kept and reported" );
        // Issues #392 and #393: source markup can carry an author's notes without a nested HTML element.
        const string annotated = "<h3>Izvori<!-- translator's note --> i dela</h3>";
        session.UpdateDraft( buffer, refreshed.Replace( "<h3>Izvori &amp; dela</h3>", annotated, StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var noted = CitationRefresh.Prepare( session.Project.Citations, session.Project.After!, ct: TestContext.Current.CancellationToken );
        Assert.True( noted.Changes.IsEmpty
            && noted.Kept is [ { Reason: CitationRefreshKeptReason.HeadingEdited } ]
            && session.Project.After!.GetDocumentSource( InsertionChapter ).Contains( annotated, StringComparison.Ordinal ),
            "Refresh proposed overwriting an author's comment in the bibliography heading" );
    }
}
