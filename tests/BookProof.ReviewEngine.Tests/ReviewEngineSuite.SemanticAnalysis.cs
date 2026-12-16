using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.ReviewEngine.Tests;

internal sealed partial class ReviewEngineSuite
{
    [ JsonSerializable( typeof( InspectionRow ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;

    private async Task SemanticAnalysis()
    {
        // #656 transfers this analysis scenario unchanged from CoreSuite.NavigationAndValidation.
        await Test( "Validation source ranges identify duplicate IDs and anonymous elements in exact serialized Unicode source",
            async () =>
            {
                var book = await Html( "<p id='same'>😀 First</p>\r\n<p id='same' data-special='x>y'>Second</p><p hidden='hidden'>Hidden</p>", "<link rel='stylesheet' href='rules.css'/>" );
                book.Resources[ "rules.css" ] = [ .. "p{display:none;position:absolute}"u8 ];
                book.AttachStyles();
                var source = book.Documents[ 0 ].Serialize();
                var rows = Inspector.Inspect( book, new ValidationProfile() );
                var liveFindings = ReviewAnalysis.Inspect( new ReviewProject
                {
                    After = book
                } ).ToArray();
                Check( liveFindings.Length < rows.Count && liveFindings.SequenceEqual( rows.Where( row => row.Category == InspectionRow.IssueCategory ) ) );
                var duplicate = rows.Single( row => row.Name == "Duplicate ID" ).Source!;
                var expected = source.IndexOf( "<p id='same' data-special", StringComparison.Ordinal );
                Check( duplicate.Offset == expected && duplicate.Text == source && duplicate is { Side: BookSide.Revision, Line: 2 } && source.Substring( expected, duplicate.Length ) == "<p id='same' data-special='x>y'>" );
                Check( rows.Single( row => row.Name == "Hidden content" ).Source!.Offset == source.IndexOf( "<p hidden", StringComparison.Ordinal ) );
                var css = rows.Single( row => row.Name == "CSS hides content" ).Source!;
                Check( css is { Path: "rules.css", Offset: null, Text: "p{display:none;position:absolute}" } );
                Check( Inspector.Inspect( book, new ValidationProfile(), BookSide.Original ).Single( row => row.Name == "Duplicate ID" ).Source!.Side == BookSide.Original );
                var doc = book.Documents[ 0 ];
                doc.Dom.QuerySelector( "p" )!.SetAttribute( "data-dirty", "yes" );
                Check( doc.Dirty );
                duplicate = Inspector.Inspect( book, new ValidationProfile() ).Single( row => row.Name == "Duplicate ID" ).Source!;
                source = doc.Serialize();
                Check( duplicate.Text == source && duplicate.Offset == source.IndexOf( "<p id=\"same\" data-special", StringComparison.Ordinal ) && !source.Contains( "data-bookproof-injected" ) );
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.NavigationAndValidation.
        await Test( "Semantic problem navigation distinguishes original removals revision additions and ambiguous markers",
            async () =>
            {
                var before = await Html( "<span id='old' role='doc-pagebreak' aria-label='1'></span><p>Text</p>" );
                var after = await Html( "<span id='new' role='doc-pagebreak' aria-label='2'></span><p>Text</p>" );
                var rows = SemanticInspector.CompareSemantics( before, after );
                var removed = rows.Single( row => row.Name == "Page marker removed" ).Source!;
                var added = rows.Single( row => row.Name == "Page marker added" ).Source!;
                Check( removed.Side == BookSide.Original && removed.Text.Substring( removed.Offset!.Value, removed.Length ).Contains( "id='old'" ) );
                Check( added.Side == BookSide.Revision && added.Text.Substring( added.Offset!.Value, added.Length ).Contains( "id='new'" ) );
                var revisedContext = await Html( "<span id='old' role='doc-pagebreak' aria-label='1'></span><p>Changed text</p>" );
                var context = SemanticInspector.CompareSemantics( before, revisedContext ).Single( row => row.Name == "Page context changed" );
                Check( context.DisplayDetail == context.Detail && context.Detail.Contains( "BEFORE" ) && context.Detail.Contains( "AFTER" ) );
                using var json = JsonDocument.Parse( JsonSerializer.Serialize( context, FixtureJson.Default.InspectionRow ) );
                Check( json.RootElement.GetProperty( nameof( InspectionRow.Detail ) ).GetString() == context.Detail &&
                       !json.RootElement.TryGetProperty( nameof( InspectionRow.DisplayDetail ), out _ ) );
                var duplicate = await Html( "<span id='same' role='doc-pagebreak' aria-label='1'></span><span id='same' role='doc-pagebreak' aria-label='2'></span>" );
                Check( SemanticInspector.CompareSemantics( await Html( "<p>No pages</p>" ), duplicate ).Where( row => row.Name == "Page marker added" ).All( row => row.Source is { Offset: null } ) );
            } );

        // Introduced by commit 3f7c027b ("Route every remaining visible caption through a localization catalog"); no
        // issue is recorded for it. It protects captions from the domain catalog while report fields stay invariant.
        await Test( "Core captions shown on the desktop use the domain catalog while report fields stay invariant",
            async () =>
            {
                Check( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ).Name == ErrorText.BodyTextStyle );
                Check( BookStyles.Defaults.Single( style => style.Id == BookStyles.HeadingId( 2 ) ).Name == ErrorText.Format( ErrorText.HeadingStyle, 2 ) );
                var interfaceCulture = CultureInfo.CurrentUICulture;
                try
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn-RS" );
                    var body = BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId );
                    Check( body.Name == ErrorText.Resources.GetString( nameof( ErrorText.BodyTextStyle ), CultureInfo.InvariantCulture )
                           && BookStyles.DisplayName( body ) == ErrorText.BodyTextStyle && BookStyles.DisplayName( body ) != body.Name,
                        "Default style names in the book depend on the interface language or are not shown translated" );
                    var renamed = body with
                    {
                        Name = "Uvod"
                    };
                    Check( BookStyles.DisplayName( renamed ) == renamed.Name, "A renamed default style lost its saved name" );
                }
                finally
                {
                    CultureInfo.CurrentUICulture = interfaceCulture;
                }
                const string import = "@import \"base.css\";\np { background: url(paper.png) }";
                Check( SourceNavigation.ReferenceAt( import, import.IndexOf( "base", StringComparison.Ordinal ) + 1, css: true ).Kind == "@import" );
                Check( SourceNavigation.ReferenceAt( import, import.IndexOf( "paper", StringComparison.Ordinal ) + 1, css: true ).Kind == "url" );

                var book = await Html( "<p>x</p>", "<meta name='author' content='Ana'/>" );
                Check( book.Metadata.Any( item => item is { Name: "title", Attributes: "title" } ) && book.Metadata.Any( item => item is { Name: "author", Value: "Ana", Attributes: "meta[name]" } ),
                    "Standalone metadata provenance used prose instead of markup names" );

                var before = await Html( "<p>A<a href='#n1' epub:type='noteref'>1</a></p><aside id='n1' epub:type='footnote'><p>Note</p></aside>" );
                var after = await Html( "<p>A</p>" );
                var wholeBook = SemanticInspector.CompareSemantics( before, after ).First( row => row.Location == "Whole book" );
                Check( wholeBook.DisplayLocation == ErrorText.InspectionWholeBookLocation, "Book-wide comparison locations bypassed the catalog" );
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.Projections.
        await Test( "Page marker inside a word neither inserts space nor loses identity",
            async () =>
            {
                var a = await Html( "<p>filo<a id='page12' role='doc-pagebreak' aria-label='12'></a>zofija</p>" );
                var b = await Html( "<p>filozofija</p>" );
                var c = Compare( a, b );
                Check( c.Changes.Count == 0 );
                Check( c.Before.Pages.Count == 1 );
                Check( c.Before.Pages[ 0 ].Label == "12" );
                Check( SemanticInspector.CompareSemantics( a, b ).Any( x => x is { Name: "Page marker removed", Severity: "Error" } ) );
            } );

        // Introduced with the imported source in commit f19c93bd ("Import BookProof source from supplied archive"); no
        // issue is recorded for it. It protects reporting a moved page marker when the surrounding text is identical.
        await Test( "Moving a page marker is reported even with identical text",
            async () =>
            {
                const string marker = "<a id='p1' role='doc-pagebreak' aria-label='1'></a>";
                var a = await Html( "<p>one " + marker + "two three four five six seven eight nine ten eleven twelve</p>" );
                var b = await Html( "<p>one two three four five six seven " + marker + "eight nine ten eleven twelve</p>" );
                Check( Compare( a, b ).Changes.Count == 0 );
                Check( SemanticInspector.CompareSemantics( a, b ).Any( x => x.Name == "Page context changed" ) );
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.Projections.
        await Test( "Changed note associations are audited outside lexical comparison",
            async () =>
            {
                var a = await Html( "<p>Text" + NoteReferenceMarkup + ".</p>" + FootnoteMarkup );
                var b = await Html( "<p>Text" + NoteReferenceMarkup + ".</p>" + FootnoteMarkup.Replace( "Tekst", "Drugi tekst" ) );
                Check( SemanticInspector.CompareSemantics( a, b ).Any( x => x.Name == "Footnote text changed" ) );
            } );

        // Issue #13 (CODE-09): CSS and textual EPUB resources are editable with validation; this protects drafts of
        // CSS, the package and XHTML that apply together and restore through the book history.
        await Test( "CSS package XML and XHTML drafts apply together and restore through book history",
            async () =>
            {
                var book = await ResourceBook();
                var original = book.Resources.ToDictionary( item => item.Key, item => item.Value );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var css = session.Open( BookSide.Revision, "theme.css" );
                var package = session.Open( BookSide.Revision, "book.opf" );
                var content = session.Open( BookSide.Revision, "book.xhtml" );
                const string editedCss = "/* Č exact source */\r\np { color: #123456; font-size: 22px; -vendor-rule: retained; }\r\n";
                session.UpdateDraft( css, editedCss );
                session.UpdateDraft( package, "<?xml version='1.0' encoding='windows-1252'?>\n" + RetitledPackage( package, "Edited package" ) );
                session.UpdateDraft( content, content.Draft.Replace( "OCR error", "Staged paragraph", StringComparison.Ordinal ) );
                Check( !css.ReadOnly && !package.ReadOnly && css.Error is null && package.Error is null );

                var previewTitle = "";
                var previewCss = "";
                var analysis = new ReviewAnalysis( project =>
                {
                    previewTitle = project.After!.Title;
                    previewCss = project.After.GetResourceSource( css.Path );
                    return ReviewAnalysis.Inspect( project );
                } );
                Check( await analysis.PreviewDraftsAsync( session ) is not null );
                Check( previewTitle == "Edited package" && previewCss == editedCss );
                Check( book.Title != previewTitle && book.GetResourceSource( css.Path ) == css.Baseline );

                await session.ApplyDraftsAsync();
                var applied = session.Project.After!;
                Check( applied.Title == "Edited package" && applied.GetResourceSource( css.Path ) == editedCss );
                Check( package.Draft.StartsWith( "<?xml version='1.0' encoding='utf-8'?>", StringComparison.Ordinal ) );
                Check( session is { HasDrafts: false, HistoryCount: 1 } );
                using ( var design = new DesignDocument( applied.GetDocumentSource( content.Path ), applied, content.Path ) )
                {
                    var paragraph = design.Blocks.First( element => element.LocalName == "p" );
                    Check( DesignDocument.Formatting( paragraph )[ "font-size" ] == "22px", "Applied CSS was absent from Design" );
                }
                var reloaded = await Book.LoadBytesAsync( "edited.epub", await applied.ExportBytesAsync() );
                Check( reloaded.Title == "Edited package" && reloaded.GetResourceSource( css.Path ) == editedCss );
                Check( reloaded.GetDocumentSource( content.Path ).Contains( "Staged paragraph", StringComparison.Ordinal ) );
                Check( original.Where( item => item.Key is not ( "theme.css" or "book.opf" or "book.xhtml" ) )
                    .All( item => reloaded.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
                Check( applied.OriginalContent.SequenceEqual( book.OriginalContent ), "Source editing changed imported archive bytes" );

                await session.UndoAsync();
                Check( session.Project.After!.Title == book.Title && css.Draft == Book.Decode( original[ css.Path ] ) );
                await session.RedoAsync();
                Check( session.Project.After!.Title == "Edited package" && css.Draft == editedCss );
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.ReviewDecisions.
        await Test( "Only current committed analysis can prune external content changes and pruning marks the project unsaved once",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture();
                foreach ( var change in comparison.Changes )
                {
                    session.MarkReviewed( change, true );
                }

                var analysis = new ReviewAnalysis();
                await analysis.PrepareAsync( session.Project, session.ChangeVersion );
                session.Project.After!.FindDocument( "a.xhtml" )!.Edit( dom => dom.Body!.TextContent = "Completely changed content" );
                session.MarkSaved();
                Check( !analysis.ReconcileReviewDecisions( session ) && session.Project.Reviewed.Count == comparison.Changes.Count, "Stale analysis pruned current decisions" );
                await analysis.PrepareAsync( session.Project, session.ChangeVersion );
                var version = session.ChangeVersion;
                Check( analysis.ReconcileReviewDecisions( session ), "Current analysis retained obsolete content decisions" );
                Check( session.Project.Reviewed.Count == 2 && session.Dirty && session.ChangeVersion == version + 1, "Pruning did not retain the untouched file and record one project mutation" );
                Check( !analysis.ReconcileReviewDecisions( session ) && session.ChangeVersion == version + 1, "Unchanged analysis repeatedly dirtied the project" );
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.ReviewDecisions.
        await Test( "A saved project keeps matching decisions and removes unknown identities only after current analysis",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture();
                var selected = comparison.Changes.Last();
                var project = new ReviewProject
                {
                    Before = session.Project.Before,
                    After = session.Project.After,
                    Reviewed = [ selected.Fingerprint, "obsolete identity" ]
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
                try
                {
                    await project.SaveAsync( path );
                    var loaded = new EditingSession( await ReviewProject.LoadAsync( path ) );
                    Check( loaded.Project.Reviewed.Count == 2, "Loading silently rewrote persisted review state" );
                    var analysis = new ReviewAnalysis();
                    await analysis.PrepareAsync( loaded.Project, loaded.ChangeVersion );
                    Check( analysis.ReconcileReviewDecisions( loaded ) && loaded.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "Current analysis did not retain the saved matching identity" );
                    await loaded.Project.SaveAsync( path );
                    Check( ( await ReviewProject.LoadAsync( path ) ).Reviewed.SetEquals( [ selected.Fingerprint ] ), "The reconciled decision did not survive another round trip" );
                }
                finally
                {
                    File.Delete( path );
                }
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.WorkspaceAndSource.
        await Test( "Analysis snapshots stay immutable and superseded results cannot publish",
            async () =>
            {
                using var entered = new ManualResetEventSlim();
                using var release = new ManualResetEventSlim();
                var firstSource = "";
                var calls = 0;
                var project = new ReviewProject
                {
                    After = await LoadSourceSample( "revision.epub" )
                };
                var source = project.After.GetDocumentSource( "book.xhtml" );
                var analysis = new ReviewAnalysis( snapshot =>
                {
                    if ( Interlocked.Increment( ref calls ) != 1 )
                    {
                        return ReviewAnalysis.Inspect( snapshot );
                    }

                    firstSource = snapshot.After!.GetDocumentSource( "book.xhtml" );
                    entered.Set();
                    return release.Wait( TimeSpan.FromSeconds( 20 ) ) ? ReviewAnalysis.Inspect( snapshot ) : throw new TimeoutException();
                } );
                var old = analysis.PrepareAsync( project, 1 );
                Check( await Task.Run( () => entered.Wait( TimeSpan.FromSeconds( 20 ) ) ) );
                await project.After.ReplaceDocumentSourceAsync( "book.xhtml", source.Replace( "</body>", "<p>new content</p></body>" ) );
                var current = analysis.PrepareAsync( project, 2 );
                release.Set();
                Check( !await old && await current && firstSource == source && analysis.Validation.Version == 2 );
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.WorkspaceAndSource.
        await Test( "Immutable resource versions freeze navigation inputs and invalidate comparison only on replacement",
            async () =>
            {
                var project = new ReviewProject
                {
                    Before = await LoadSourceSample( "original.html" ),
                    After = await LoadSourceSample( "revision.epub" )
                };
                byte[] input = [ 1, 2, 3 ];
                var book = project.After;
                book.Resources[ "asset.bin" ] = [ .. input ];
                var analysis = new ReviewAnalysis();
                await analysis.PrepareAsync( project, 1 );
                var captured = NavigationInput.Capture( book, [] );
                var revision = book.Resources.Revision;
                input[ 0 ] = 8;
                book.Resources[ "asset.bin" ] = [ 1, 2, 3 ];
                Check( book.Resources.Revision == revision && analysis.IsComparisonCurrent( project ) );
                await analysis.PrepareAsync( project, 2 );
                Check( analysis is { ComparisonRuns: 1, ValidationRuns: 1 } );
                book.Resources[ "asset.bin" ] = book.Resources[ "asset.bin" ].SetItem( 0, 9 );
                Check( book.Resources.Revision == revision + 1 && !analysis.IsComparisonCurrent( project ) && captured.Resources[ "asset.bin" ][ 0 ] == 1 );
                await analysis.PrepareAsync( project, 3 );
                Check( analysis.IsComparisonCurrent( project ) && analysis is { ComparisonRuns: 2, ValidationRuns: 2 } );
            } );

        // #656 transfers this analysis scenario unchanged from CoreSuite.WorkspaceAndSource.
        await Test( "Review analysis caches content work across view changes and invalidates tracked resources documents and profiles",
            async () =>
            {
                var project = new ReviewProject
                {
                    Before = await LoadSourceSample( "original.html" ),
                    After = await LoadSourceSample( "revision.epub" )
                };
                var analysis = new ReviewAnalysis();
                await analysis.PrepareAsync( project, 1 );
                var comparison = analysis.Comparison;
                var validation = analysis.Validation;
                project.Workspace.ThreeWay = true;
                new EditingSession( project ).ShowPdfPage( 2 );
                await analysis.PrepareAsync( project, 2 );
                Check( ReferenceEquals( comparison, analysis.Comparison ) && ReferenceEquals( validation, analysis.Validation ) && analysis is { ComparisonRuns: 1, ValidationRuns: 1 } );
                project.After.Resources[ "unused.bin" ] = [ 1, 2, 3 ];
                await analysis.PrepareAsync( project, 3 );
                Check( analysis is { ComparisonRuns: 2, ValidationRuns: 2 } );
                var paragraph = project.After.Documents[ 0 ].Dom.QuerySelector( "p" )!;
                paragraph.TextContent += " changed";
                Check( project.After.Documents[ 0 ].Dirty );
                await analysis.PrepareAsync( project, 4 );
                Check( analysis is { ComparisonRuns: 3, ValidationRuns: 3 } );
                new EditingSession( project ).ChangeValidationProfile( project.Profile with
                {
                    AllowInlineStyles = !project.Profile.AllowInlineStyles
                } );
                await analysis.PrepareAsync( project, 5 );
                Check( analysis.ValidationRuns == 4 );
                await analysis.PrepareAsync( project, 6, true );
                Check( analysis is { ValidationRuns: 5, Validation.Version: 6 } );
                analysis.Clear();
                Check( analysis.Comparison is null && analysis.Validation.Report is null );
            } );
    }
}
