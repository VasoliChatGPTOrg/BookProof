namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task NavigationAndValidation()
    {
        await Test( "Scan pages align to a book by their text despite headers, page numbers, OCR errors and hyphenated line breaks",
            async () =>
            {
                var html = "<html><body>" + string.Concat( Enumerable.Range( 0, 60 ).Select( index => $"<p>{Sentence( index )}</p>" ) ) + "</body></html>";
                var book = await Book.LoadBytesAsync( "aligned.html", System.Text.Encoding.UTF8.GetBytes( html ) ).ConfigureAwait( false );
                var options = new CompareOptions( Scope: TextScope.All );
                var projection = TextProjection.Build( book, options );

                var alignment = PdfTextAlignment.Build( projection, new( [ .. Enumerable.Range( 1, 6 ).Select( Page ) ] ), options );
                Check( alignment.LocatedPages == 5 && alignment.OffsetOf( 6 ) is null, $"{alignment.LocatedPages} pages were located" );
                Check( Enumerable.Range( 1, 5 ).All( page => alignment.OffsetOf( page ) is { } start && start >= Offset( ( page - 1 ) * 10 ) && start < Offset( ( page - 1 ) * 10 + 1 ) ),
                    "A page did not start at its first sentence" );
                Check( alignment.PageAt( Offset( 12 ) + 20 ) == 2 && alignment.PageAt( Offset( 35 ) ) == 4 && alignment.PageAt( Offset( 59 ) ) == 5,
                    "A book position did not resolve to the page that shows its text" );
                var plate = PdfTextAlignment.Build( projection, new( [ .. Enumerable.Range( 1, 5 ).Select( page => Page( page == 3 ? 6 : page ) ) ] ), options );
                Check( plate.LocatedPages == 4 && plate.OffsetOf( 3 ) is { } between && between > plate.OffsetOf( 2 ) && between < plate.OffsetOf( 4 ),
                    "A plate between located pages did not stand between them" );
                return;

                string Sentence( int index ) => $"Sentence {index} reasons about judgement{index} and taste{index} with care.";

                // Six pages of ten sentences; each repeats a running header and ends with its page number. Page 2 breaks a word
                // with a soft hyphen at a line end, page 4 has OCR errors, and page 6 is an unrelated insert.
                string Page( int page ) => page == 6
                    ? "Plate: an engraving without any of the book's words."
                    : "Critique of Judgement\n" + string.Join( "\n", Enumerable.Range( ( page - 1 ) * 10, 10 ).Select( Sentence ) )
                        .Replace( "judgement12", "judge\u00AD\nment12" )
                        .Replace( "with care", page == 4 ? "w1th caer" : "with care" ) + $"\n{page}";

                int Offset( int sentence ) => projection.Text.IndexOf( $"Sentence {sentence} ", StringComparison.Ordinal );
            } ).ConfigureAwait( false );

        // Issue #109 (EPUB-02): selecting a heading or ID navigates to its actual location; this protects duplicate
        // headings, inline IDs and containers without inventing hidden blocks.
        await Test( "Design anchors resolve exact duplicate headings, inline IDs and containers without inventing hidden blocks",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Anchors</title></head><body><section id='chapter'><h1 id='duplicate'>Title</h1><p>Inline <span id='inline'>anchor</span>.</p><h2 id='duplicate'>Title</h2><div hidden='hidden'><p id='hidden'>Hidden</p></div></section></body></html>";
                using var model = new DesignDocument( source );
                Check( model.BlockAtAnchor( "duplicate", source.IndexOf( "<h2", StringComparison.Ordinal ) ) == 2 );
                Check( model.BlockAtAnchor( "inline", null ) == 1 && model.BlockAtAnchor( "chapter", null ) == 0 );
                Check( model.BlockAtAnchor( "hidden", null ) is null && model.BlockAtAnchor( "missing", null ) is null );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Validation source ranges identify duplicate IDs and anonymous elements in exact serialized Unicode source",
            async () =>
            {
                var book = await Html( "<p id='same'>😀 First</p>\r\n<p id='same' data-special='x>y'>Second</p><p hidden='hidden'>Hidden</p>", "<link rel='stylesheet' href='rules.css'/>" ).ConfigureAwait( false );
                book.Resources[ "rules.css" ] = [ .. Encoding.UTF8.GetBytes( "p{display:none;position:absolute}" ) ];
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
            } ).ConfigureAwait( false );
        await Test( "Semantic problem navigation distinguishes original removals revision additions and ambiguous markers",
            async () =>
            {
                var before = await Html( "<span id='old' role='doc-pagebreak' aria-label='1'></span><p>Text</p>" ).ConfigureAwait( false );
                var after = await Html( "<span id='new' role='doc-pagebreak' aria-label='2'></span><p>Text</p>" ).ConfigureAwait( false );
                var rows = Inspector.CompareSemantics( before, after );
                var removed = rows.Single( row => row.Name == "Page marker removed" ).Source!;
                var added = rows.Single( row => row.Name == "Page marker added" ).Source!;
                Check( removed.Side == BookSide.Original && removed.Text.Substring( removed.Offset!.Value, removed.Length ).Contains( "id='old'" ) );
                Check( added.Side == BookSide.Revision && added.Text.Substring( added.Offset!.Value, added.Length ).Contains( "id='new'" ) );
                var revisedContext = await Html( "<span id='old' role='doc-pagebreak' aria-label='1'></span><p>Changed text</p>" ).ConfigureAwait( false );
                var context = Inspector.CompareSemantics( before, revisedContext ).Single( row => row.Name == "Page context changed" );
                Check( context.DisplayDetail == context.Detail && context.Detail.Contains( "BEFORE" ) && context.Detail.Contains( "AFTER" ) );
                using var json = System.Text.Json.JsonDocument.Parse( System.Text.Json.JsonSerializer.Serialize( context ) );
                Check( json.RootElement.GetProperty( nameof( InspectionRow.Detail ) ).GetString() == context.Detail &&
                       !json.RootElement.TryGetProperty( nameof( InspectionRow.DisplayDetail ), out _ ) );
                var duplicate = await Html( "<span id='same' role='doc-pagebreak' aria-label='1'></span><span id='same' role='doc-pagebreak' aria-label='2'></span>" ).ConfigureAwait( false );
                Check( Inspector.CompareSemantics( await Html( "<p>No pages</p>" ).ConfigureAwait( false ), duplicate ).Where( row => row.Name == "Page marker added" ).All( row => row.Source is { Offset: null } ) );
            } ).ConfigureAwait( false );
        await Test( "Source overview preferences persist by source and resource and default off in older workspace JSON",
            async () =>
            {
                var before = await Html( "<p>Original</p>" ).ConfigureAwait( false );
                var after = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ) ).ConfigureAwait( false );
                var project = new ReviewProject
                {
                    Before = before,
                    After = after
                };
                project.Workspace.ViewFor( BookSide.Original, before.Documents[ 0 ].Path ).ShowSourceOverview = true;
                project.Workspace.ViewFor( BookSide.Revision, "book.xhtml" ).ShowSourceOverview = true;
                var path = Path.Combine( Path.GetTempPath(), "bookproof-overview-" + Guid.NewGuid().ToString( "N" ) + ".bookproof" );
                var bytes = after.Resources.ToDictionary( item => item.Key, item => item.Value.ToArray() );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    Check( loaded.Workspace.ViewFor( BookSide.Original, before.Documents[ 0 ].Path ).ShowSourceOverview && loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" ).ShowSourceOverview );
                    Check( bytes.All( item => loaded.After!.Resources[ item.Key ].SequenceEqual( item.Value ) ) && !loaded.Workspace.ViewFor( BookSide.Revision, "nav.xhtml" ).ShowSourceOverview );
                    var json = System.Text.Json.Nodes.JsonNode.Parse( System.Text.Json.JsonSerializer.Serialize( loaded.Workspace, ValidationProfile.JsonOptions ) )!;
                    foreach ( var entry in json[ "Documents" ]!.AsObject() )
                    {
                        entry.Value!.AsObject().Remove( "ShowSourceOverview" );
                    }

                    var legacy = System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>( json.ToJsonString(), ValidationProfile.JsonOptions );
                    var restored = WorkspaceState.Restore( legacy, before, after, false );
                    Check( restored.Documents.Values.All( view => !view.ShowSourceOverview ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        await Test( "Incomplete validation profiles fail explicitly instead of producing successful counters",
            async () =>
            {
                var book = await Html( "<p>Validate</p>" ).ConfigureAwait( false );
                var profile = new ValidationProfile
                {
                    AllowedElements = null!
                };
                var rejected = false;
                try
                {
                    Inspector.Inspect( book, profile );
                }
                catch ( InvalidDataException ex )
                {
                    rejected = ex.Message.Contains( "AllowedElements" );
                }
                Check( rejected );
                Check( Inspector.Inspect( book, new ValidationProfile() ).All( r => r.Severity != "Error" ) );
            } ).ConfigureAwait( false );
        // Issue #111 (FIND-01): search states what it targets; this protects literal source search with Unicode
        // offsets, case rules and the actual line positions of its matches.
        await Test( "Literal source search preserves Unicode offsets, case rules and actual line positions",
            () =>
            {
                const string source = "<p>😀 č ć</p>\r\n<p>Č ć Ж</p>";
                var input = new SourceSearchInput( BookSide.Original, "text.xhtml", source, true );
                var result = SourceSearch.Find( [ input ], "Č ć" );
                Check( result.Matches.Count == 2 && !result.Truncated );
                Check( result.Matches[ 0 ].Offset == source.IndexOf( "č ć", StringComparison.Ordinal ) && result.Matches[ 1 ] is { Line: 2, Column: 4 } );
                Check( result.Matches.All( m => m.Document.ReadOnly && source.Substring( m.Offset, m.Length ).Equals( "č ć", StringComparison.OrdinalIgnoreCase ) ) );
                Check( SourceSearch.Find( [ input ], "c c" ).Matches.Count == 0 && SourceSearch.Find( [ input ], "c\u030c" ).Matches.Count == 0 );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Source search never crosses resources and identifies truncated or cancelled work",
            () =>
            {
                var inputs = new[]
                {
                    new SourceSearchInput( BookSide.Revision, "one.xhtml", "first needle needle", false ),
                    new SourceSearchInput( BookSide.Revision, "two.xhtml", "second needle", false )
                };
                Check( SourceSearch.Find( inputs, "first needle needle second" ).Matches.Count == 0 );
                var limited = SourceSearch.Find( inputs, "needle", 2 );
                Check( limited is { Truncated: true, Matches.Count: 2 } && limited.Matches.All( m => m.Document.Path == "one.xhtml" ) );
                Check( SourceSearch.Find( inputs, "", 2 ).Matches.Count == 0 );
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                var stopped = false;
                try
                {
                    SourceSearch.Find( inputs, "needle", ct: cancelled.Token );
                }
                catch ( OperationCanceledException )
                {
                    stopped = true;
                }
                Check( stopped );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Issue #112 (MODE-05): a location holds the source, resource, element and text offset and the selection
        // direction; this protects those parts instead of lines or pixels.
        await Test( "Document locations retain semantic offsets, source positions and directional selection",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Positions</title></head><body><p id='p'>A &amp; <em>😀 Ж</em> tail.</p><p>Second.</p></body></html>";
                using var model = new DesignDocument( source );
                var offset = source.IndexOf( "Ж", StringComparison.Ordinal ) + 1;
                var active = model.LocationAtSource( BookSide.Original, "text.xhtml", offset );
                Check( active is { Side: BookSide.Original, Path: "text.xhtml", ElementId: "p", BlockIndex: 0 } && active.SourceOffset == offset && active.TextOffset == "A & 😀 Ж".Length );
                var anchor = model.LocationAtSource( BookSide.Original, "text.xhtml", source.IndexOf( "tail", StringComparison.Ordinal ) + 4 );
                Check( new DocumentSelection( anchor, active ).Direction == SelectionDirection.Backward && new DocumentSelection( active, anchor ).Direction == SelectionDirection.Forward );
                Check( new DocumentSelection( active, active ).Direction == SelectionDirection.None );
                var second = model.LocationAtSource( BookSide.Revision, "text.xhtml", source.IndexOf( "Second", StringComparison.Ordinal ) + 3 );
                Check( second is { BlockIndex: 1, ElementId: null, TextOffset: 3 } );
                Check( model.LocationAtSource( BookSide.Original, "text.xhtml", 0 ) is { SourceOffset: 0, BlockIndex: null } );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Portable workspace preserves reverse selections and sanitizes malformed selection locations",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var project = new ReviewProject
                {
                    After = book
                };
                var view = project.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
                view.Selection = new( new( BookSide.Revision, "book.xhtml" )
                {
                    SourceOffset = 120
                }, new( BookSide.Revision, "book.xhtml" )
                {
                    SourceOffset = 100
                } );
                view.Position = view.Selection.Active;
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    var restored = loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
                    Check( restored is { Selection: { Direction: SelectionDirection.Backward, Anchor.SourceOffset: 120, Active.SourceOffset: 100 }, SelectionStart: 100, SelectionEnd: 120 } );
                    Check( book.Resources.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
                    view.Selection = new( null!, new( BookSide.Original, "missing.xhtml" ) );
                    view.SelectionStart = 10;
                    view.SelectionEnd = 15;
                    view.Position = new( BookSide.Revision, "book.xhtml" )
                    {
                        SourceOffset = 10,
                        BlockIndex = int.MaxValue
                    };
                    var clean = WorkspaceState.Restore( project.Workspace, null, book, false ).ViewFor( BookSide.Revision, "book.xhtml" );
                    Check( clean.Selection is { Direction: SelectionDirection.Backward, Anchor.SourceOffset: 15, Active.SourceOffset: 10 } && clean.Position?.BlockIndex is null );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        // Issue #113 (MODE-06): changing views keeps the selection and reading location; this protects semantic
        // locations that resolve back to entity-aware source boundaries, including in original HTML.
        await Test( "Semantic locations resolve back to entity-aware source boundaries including original HTML",
            () =>
            {
                const string source = "<html><head><title>Positions</title></head><body><p id='p'>A &amp; <em data-x='a>b'>😀 Ж</em> tail.<br>End.</p></body></html>";
                using var model = new DesignDocument( source );
                foreach ( var textOffset in new[] { 0, 4, 6, 8 } )
                {
                    var location = new DocumentLocation( BookSide.Original, "original.html", "p", textOffset )
                    {
                        BlockIndex = 0
                    };
                    var resolved = model.SourceOffsetAtLocation( location );
                    Check( resolved is not null && model.LocationAtSource( BookSide.Original, "original.html", resolved.Value ).TextOffset == textOffset );
                }
                var raw = source.IndexOf( "a>b", StringComparison.Ordinal ) + 1;
                var exact = model.LocationAtSource( BookSide.Original, "original.html", raw );
                Check( model.SourceOffsetAtLocation( exact ) == raw && model.SourceOffsetAtLocation( new( BookSide.Original, "original.html", "missing" ) ) is null );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Reading and PDF view preferences restore safely and replacing one book retains its peer",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Original, await Sample( "original.html" ).ConfigureAwait( false ) );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ).ConfigureAwait( false ) );
                var original = session.Workspace.ViewFor( BookSide.Original, "original.html" );
                original.Reading = new( new( BookSide.Original, "original.html" )
                {
                    BlockIndex = 0
                }, .4 );
                session.Workspace.ReadingResources[ BookSide.Original ] = "original.html";
                var revision = session.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
                revision.SourceHorizontalOffset = double.NaN;
                revision.Reading = new( new( BookSide.Revision, "book.xhtml" )
                {
                    BlockIndex = int.MaxValue
                }, double.NaN );
                session.Workspace.PdfView = new()
                {
                    Zoom = double.NaN,
                    ViewportX = - 1,
                    ViewportY = double.PositiveInfinity,
                    Page = - 10
                };
                var restored = WorkspaceState.Restore( session.Workspace, session.Project.Before, session.Project.After, true );
                Check( restored.ViewFor( BookSide.Revision, "book.xhtml" ).Reading is { Fraction: 0, Location: { BlockIndex: null } } && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SourceHorizontalOffset == 0 );
                Check( restored.PdfView is { Zoom: 1, ViewportX: 0, ViewportY: 0, Page: 1 } && restored.ReadingResources[ BookSide.Original ] == "original.html" );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ).ConfigureAwait( false ) );
                Check( ReferenceEquals( original, session.Workspace.ViewFor( BookSide.Original, "original.html" ) ) && !session.Workspace.Documents.ContainsKey( "Revision:book.xhtml" ) && session.Workspace.ReadingResources[ BookSide.Original ] == "original.html" );
            } ).ConfigureAwait( false );
        await Test( "Synchronization groups persist every pair and migrate legacy preferences",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    foreach ( var group in new[]
                             {
                                 SyncPanes.Books,
                                 SyncPanes.Pdf | SyncPanes.Original,
                                 SyncPanes.Pdf | SyncPanes.Revision,
                                 SyncPanes.All
                             } )
                    {
                        var project = new ReviewProject
                        {
                            After = book
                        };
                        project.Workspace.SyncGroup = group;
                        await project.SaveAsync( path ).ConfigureAwait( false );
                        var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                        Check( loaded.Workspace.EffectiveSyncGroup == group );
                        Check( WorkspaceState.Restore( loaded.Workspace, null, book, false ).EffectiveSyncGroup == group );
                    }
                    Check( WorkspaceState.Restore( new()
                    {
                        FollowPdf = false
                    }, null, book, false ).EffectiveSyncGroup == SyncPanes.Books );
                    Check( WorkspaceState.Restore( new()
                    {
                        SyncGroup = ( SyncPanes ) 99
                    }, null, book, false ).EffectiveSyncGroup == SyncPanes.All );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        await Test( "Navigation aligns matched tokens across different wrapping inline markup and resource splits",
            async () =>
            {
                var original = await Html( "<h1>Title</h1><p id='first'>Alpha <em>unchanged</em> text with old ending.</p><p id='last'>Gamma end.</p>", name: "original.html" ).ConfigureAwait( false );
                var revision = await MultiDocumentFixture(
                    ( "one.html", "<h1>Title</h1>" ),
                    ( "two.html", "<p id='different'>Alpha&#160;  \n<strong>unchanged</strong> text with new ending.</p><p>Gamma end.</p>" ) ).ConfigureAwait( false );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );
                var target = map.Map( new( BookSide.Original, "original.html", "first", 8 ), BookSide.Revision );
                Check( target is { Location: { Path: "two.html", ElementId: "different" }, Approximate: false } );
                using var model = new DesignDocument( revision.Documents[ 1 ].OriginalHtml );
                Check( model.LocationAtSource( BookSide.Revision, "two.html", target!.Location.SourceOffset!.Value ).TextOffset == target.Location.TextOffset );
                Check( map.Map( target.Location, BookSide.Original )?.Location is { Path: "original.html", TextOffset: 8 } );
                var comparison = map.Comparison!;
                var raw = comparison.Before.Text.IndexOf( "old", StringComparison.Ordinal );
                Check( NavigationMap.MapOffset( comparison, BookSide.Original, raw ) is { Approximate: true } );
                Check( original.Documents.All( d => !d.Dirty ) && revision.Documents.All( d => !d.Dirty ) );
            } ).ConfigureAwait( false );
        await Test( "Navigation snapshots use valid drafts and reject ambiguous absent and unrelated anchors",
            async () =>
            {
                var original = await Html( "<p id='p'>Alpha stable text</p>", name: "a.html" ).ConfigureAwait( false );
                var revision = await Html( "<p id='q'>Alpha stable text</p>", name: "b.html" ).ConfigureAwait( false );
                var buffer = new SourceBuffer( BookSide.Revision, "b.html", revision.Documents[ 0 ].OriginalHtml, false );
                buffer.Update( buffer.Draft.Replace( "Alpha", "Inserted Alpha" ), false );
                buffer.Update( "<html" );
                Check( buffer.Error is not null );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [ buffer ] ) );
                Check( map.Map( new( BookSide.Original, "a.html", "p", 6 ), BookSide.Revision )?.Location.TextOffset == 15 );
                Check( map.Map( new( BookSide.Original, "a.html", "missing" ), BookSide.Revision ) is null );
                var other = await Html( "<p>Different</p>" ).ConfigureAwait( false );
                using var unrelated = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( other, [] ) );
                Check( unrelated.Map( new( BookSide.Original, "a.html", "p" ), BookSide.Revision ) is null );
                var duplicate = await Html( "<p id='p'>Alpha</p><p id='p'>stable text</p>", name: "dup.html" ).ConfigureAwait( false );
                using var ambiguous = new NavigationMap( NavigationInput.Capture( duplicate, [] ), NavigationInput.Capture( revision, [] ) );
                Check( ambiguous.Map( new( BookSide.Original, "dup.html", "p" ), BookSide.Revision ) is null );
            } ).ConfigureAwait( false );
        await Test( "PDF inverse navigation requires one calibrated physical page and preserves printed labels",
            async () =>
            {
                var original = await Html( "<p>Start <span id='i' role='doc-pagebreak' aria-label='i'></span>Alpha.</p><p><span id='ii' role='doc-pagebreak' aria-label='ii'></span>Beta.</p>", name: "original.html" ).ConfigureAwait( false );
                var revision = await Html( "<p>Start Alpha.</p><p id='beta'>Beta.</p>", name: "revision.html" ).ConfigureAwait( false );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );
                var mapping = new PageMapping();
                Check( map.FromPdf( 2, mapping, BookSide.Revision ) is null );
                mapping.Calibrate( map.OriginalPages[ 0 ], 1 );
                Check( map.FromPdf( 2, mapping, BookSide.Revision )?.Location.ElementId == "beta" );
                Check( map.PageFor( new( BookSide.Revision, "revision.html", "beta", 1 ) )?.Label == "ii" );
                mapping.Calibrate( map.OriginalPages[ 1 ], 1 );
                Check( map.FromPdf( 1, mapping, BookSide.Revision ) is null );
                Check( map.FromPdf( 3, mapping, BookSide.Original ) is null && map.OriginalPages[ 0 ].Label == "i" );
            } ).ConfigureAwait( false );
        await Test( "Synchronization mode copies safely and migrates an unlocked legacy workspace",
            () =>
            {
                Check( WorkspaceState.Restore( new()
                {
                    SyncScrolling = false
                }, null, null, false ).EffectiveSyncMode == SynchronizationMode.Manual );
                Check( WorkspaceState.Restore( new()
                {
                    SyncMode = SynchronizationMode.Manual
                }, null, null, false ).EffectiveSyncMode == SynchronizationMode.Manual );
                Check( WorkspaceState.Restore( new()
                {
                    SyncMode = ( SynchronizationMode ) 99
                }, null, null, false ).EffectiveSyncMode == SynchronizationMode.Locked );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Navigation ranges retain exact inline source endpoints and independent footnote scope",
            async () =>
            {
                var original = await Html( "<p id='p'>Alpha <em>changed</em> text.</p><p>With" + NoteReferenceMarkup + "</p>" + FootnoteMarkup, name: "a.html" ).ConfigureAwait( false );
                var revision = await Html( "<p id='p'>Alpha <em>corrected</em> text.</p><p>With" + NoteReferenceMarkup + "</p>" + FootnoteMarkup.Replace( "Tekst", "Changed" ), name: "b.html" ).ConfigureAwait( false );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );
                var comparison = Compare( original, revision );
                var change = comparison.Changes.Single();
                var range = map.RangeAt( comparison.After, BookSide.Revision, change.AfterStart, change.AfterLength )!;
                Check( range is { Start: { ElementId: "p", TextOffset: 6 }, End.TextOffset: 15, Truncated: false } );
                var source = revision.Documents[ 0 ].OriginalHtml;
                var selected = source[ range.Start.SourceOffset!.Value .. range.End.SourceOffset!.Value ];
                Check( selected == "corrected", $"Selected source: {selected}; range: {range}" );
                var notes = Compare( original, revision, TextScope.Footnotes );
                change = notes.Changes.Single();
                range = map.RangeAt( notes.After, BookSide.Revision, change.AfterStart, change.AfterLength )!;
                Check( range.Start is { BlockIndex: 2, TextOffset: 0 } && source[ range.Start.SourceOffset!.Value .. range.End.SourceOffset!.Value ] == "Changed" );
            } ).ConfigureAwait( false );
        await Test( "Navigation ranges stop at source boundaries instead of selecting an unrelated file",
            async () =>
            {
                var original = await Html( "<p>First old text</p><p>Second old text</p>", name: "original.html" ).ConfigureAwait( false );
                var revision = await MultiDocumentFixture( ( "first.html", "<p>First new text</p>" ), ( "second.html", "<p>Second new text</p>" ) ).ConfigureAwait( false );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );
                var range = map.RangeAt( BookSide.Revision, 0, map.Comparison!.After.Text.Length )!;
                Check( range is { Start: { Path: "first.html" }, End: { Path: "first.html" }, Truncated: true } && range.End.SourceOffset > range.Start.SourceOffset );
            } ).ConfigureAwait( false );
        // Issue #120 (CODE-12): a source element selection maps to its Design element and DOM inspection; this protects
        // inline IDs and the exact enclosing tag ranges.
        await Test( "Source element inspection resolves inline IDs and exact enclosing tag ranges",
            () =>
            {
                const string source = "<html><head><title>Elements</title></head><body><p id='p'>A <span id='inline' style='color:blue'>word <em>inside</em></span> tail.</p></body></html>";
                using var model = new DesignDocument( source );
                Check( model.ElementAtSourceOffset( source.IndexOf( "word", StringComparison.Ordinal ) )?.Id == "inline" );
                Check( model.ElementAtSourceOffset( source.IndexOf( "inside", StringComparison.Ordinal ) )?.LocalName == "em" );
                Check( model.ElementAtSourceOffset( source.IndexOf( "tail", StringComparison.Ordinal ) )?.Id == "p" && model.ElementAtSourceOffset( - 1 ) is null );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Issue #120 (CODE-12): element selection links source and Design; this protects duplicate block IDs, which use
        // an explicit structural location instead of a guessed ID.
        await Test( "Duplicate block IDs use an explicit structural location and never guess an ambiguous ID",
            () =>
            {
                const string source = "<html><head><title>Duplicates</title></head><body><p id='same'>First</p><p id='same'>Second</p></body></html>";
                using var model = new DesignDocument( source );
                Check( model.SourceOffsetAtLocation( new( BookSide.Revision, "text.xhtml", "same", 3 )
                {
                    BlockIndex = 1
                } ) == source.IndexOf( "Second", StringComparison.Ordinal ) + 3 );
                Check( model.SourceOffsetAtLocation( new( BookSide.Revision, "text.xhtml", "same", 3 ) ) is null );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Split scroll settings and separate viewport anchors persist and sanitize safely",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var project = new ReviewProject
                {
                    After = book
                };
                var view = project.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
                project.Workspace.SplitScrollLinks[ BookSide.Revision ] = false;
                project.Workspace.SplitScrollLinks[ BookSide.Original ] = false;
                view.CodeReading = new( new( BookSide.Revision, "book.xhtml" )
                {
                    BlockIndex = 1,
                    SourceOffset = 200
                }, .2 );
                view.DesignReading = new( new( BookSide.Revision, "book.xhtml" )
                {
                    BlockIndex = 2
                }, .6 );
                project.Workspace.CodeReadingResources[ BookSide.Revision ] = project.Workspace.DesignReadingResources[ BookSide.Revision ] = "book.xhtml";
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    var restored = loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
                    Check( !loaded.Workspace.IsSplitScrollLinked( BookSide.Revision ) && !loaded.Workspace.IsSplitScrollLinked( BookSide.Original ) );
                    Check( restored.CodeReading?.Location.BlockIndex == 1 && restored.DesignReading?.Location.BlockIndex == 2 && restored.DesignReading.Fraction == .6 );
                    Check( loaded.Workspace.CodeReadingResources[ BookSide.Revision ] == "book.xhtml" && loaded.Workspace.DesignReadingResources[ BookSide.Revision ] == "book.xhtml" );
                    view.CodeReading = new( new( BookSide.Revision, "book.xhtml" )
                    {
                        BlockIndex = int.MaxValue
                    }, double.NaN );
                    view.DesignReading = new( new( BookSide.Revision, "book.xhtml" ), double.PositiveInfinity );
                    project.Workspace.CodeReadingResources[ BookSide.Original ] = "missing.xhtml";
                    var clean = WorkspaceState.Restore( project.Workspace, null, book, false );
                    Check( clean.ViewFor( BookSide.Revision, "book.xhtml" ).CodeReading is { Fraction: 0, Location: { BlockIndex: null } } && clean.ViewFor( BookSide.Revision, "book.xhtml" ).DesignReading?.Fraction == 0 );
                    Check( !clean.CodeReadingResources.ContainsKey( BookSide.Original ) && new WorkspaceState().IsSplitScrollLinked( BookSide.Revision ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        await Test( "Printed source labels remain separate from original PDF mapping labels",
            async () =>
            {
                var original = await Html( "<p id='text'><span id='page' role='doc-pagebreak' aria-label='12'></span>Same text.</p>", name: "original.html" ).ConfigureAwait( false );
                var revision = await Html( "<p id='text'><span id='page' role='doc-pagebreak' aria-label='xii'></span>Same text.</p>", name: "revision.html" ).ConfigureAwait( false );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );
                var location = new DocumentLocation( BookSide.Revision, "revision.html", "text", 3 )
                {
                    BlockIndex = 0
                };
                Check( map.SourcePageAt( location )?.Label == "xii" && map.PageFor( location )?.Label == "12" );
                Check( map.SourcePageAt( new( BookSide.Revision, "revision.html", "missing" ) ) is null );
            } ).ConfigureAwait( false );
        // Issue #125 (FLOW-07): printed EPUB page labels stay distinct from editor pages; this protects the source
        // outline entries for printed pages, including labels without IDs.
        await Test( "Source outline explicitly identifies printed EPUB pages including labels without IDs",
            () =>
            {
                const string source = "<html><head><title>Outline</title></head><body><h1>Heading</h1><p><span role='doc-pagebreak' aria-label='vii'></span>Text <span id='numbered' role='doc-pagebreak' aria-label='42'></span>tail.</p></body></html>";
                var outline = Book.GetSourceOutline( source );
                var pages = outline.Where( m => m.Kind == SourceLandmarkKind.PrintedPage ).ToArray();
                Check( pages is [ { Id: null, PrintedLabel: "vii", Label: "EPUB page vii" }, _ ] );
                Check( pages[ 1 ].Label == "EPUB page 42 · #numbered" && source[ pages[ 0 ].Offset .. ].StartsWith( "<span role=", StringComparison.Ordinal ) );
                Check( outline.Single( m => m.Kind == SourceLandmarkKind.Heading ).Label.StartsWith( "h1", StringComparison.Ordinal ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "PDF mapping exposes exact numeric ordinal and unresolved provenance without inventing identities",
            () =>
            {
                var pages = new[]
                {
                    new PageMarker( "a#first", "10", "a", 0, 0 ),
                    new PageMarker( "a#second", "12", "a", 20, 1 ),
                    new PageMarker( "b#roman", "iv", "b", 40, 2 )
                };
                var mapping = new PageMapping
                {
                    Offset = 2
                };
                var offset = mapping.Describe( pages[ 0 ], pages );
                Check( offset is { PdfPage: 12, Basis: PageMappingBasis.Offset, Anchor: null, Problem: null } );
                mapping.Calibrate( pages[ 0 ], 3 );
                var direct = mapping.Describe( pages[ 0 ], pages );
                var numeric = mapping.Describe( pages[ 1 ], pages );
                var ordinal = mapping.Describe( pages[ 2 ], pages );
                Check( direct is { PdfPage: 3, Basis: PageMappingBasis.ExplicitAnchor } && direct.AnchorMarker == pages[ 0 ] );
                Check( mapping.Resolve( pages[ 0 ], [ .. pages, pages[ 0 ] with
                {
                    Position = 100
                } ] ) == 3 );
                Check( numeric is { PdfPage: 5, Basis: PageMappingBasis.NumericFromAnchor, Anchor.MarkerKey: "a#first" } );
                Check( ordinal is { PdfPage: 5, Basis: PageMappingBasis.OrdinalFromAnchor } && ordinal.AnchorMarker == pages[ 0 ] );
                mapping.Calibrate( pages[ 1 ], 8 );
                Check( mapping.Describe( pages[ 2 ], pages ) is { PdfPage: 9, AnchorMarker: { Key: "a#second" } } );
                mapping.Anchors.RemoveAll( a => a.MarkerKey == pages[ 1 ].Key );
                Check( mapping.Resolve( pages[ 2 ], pages ) == 5 );
                mapping.Anchors.Clear();
                Check( mapping.Describe( pages[ 2 ], pages ) is { PdfPage: null, Basis: PageMappingBasis.Unresolved, Problem: not null } );
                var duplicates = new[]
                {
                    pages[ 0 ],
                    pages[ 0 ] with
                    {
                        Order = 1
                    }
                };
                mapping.Calibrate( pages[ 0 ], 2 );
                Check( mapping.Describe( pages[ 0 ], duplicates ) is { PdfPage: null, Problem: not null } );
                Check( mapping.Describe( pages[ 0 ], [] ) is { PdfPage: null, Problem: not null } );
                mapping.Anchors.Add( new( pages[ 0 ].Key, 3 ) );
                Check( mapping.Describe( pages[ 1 ], pages ) is { PdfPage: null, Problem: not null } );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Issue #363: named workspace layouts keep unique names and survive damaged entries. Issue #498 (TD-51): stored layouts
        // drop only the entries that are null or unreadable.
        await Test( "Named layouts keep unique names, protect built-in names, survive damaged entries and change only through new lists",
            () =>
            {
                string[] reserved = [ "Editing", "Reading" ];
                var preset = new WorkspaceLayoutPreset
                {
                    InspectorHidden = true
                };
                var layouts = NamedLayouts.Save( [], " Proofing desk ", WorkspaceLayoutKind.Edit, preset );
                layouts = NamedLayouts.Save( layouts, "Wide compare", WorkspaceLayoutKind.Compare, new() );
                Check( layouts.Select( layout => layout.Name ).SequenceEqual( [ "Wide compare", "Proofing desk" ] ), "Saved layouts are not trimmed and listed newest first" );
                Check( NamedLayouts.Check( layouts, reserved, " " ) == LayoutNameProblem.Empty && NamedLayouts.Check( layouts, reserved, new string( 'x', NamedLayouts.MaximumNameLength + 1 ) ) == LayoutNameProblem.TooLong
                    && NamedLayouts.Check( layouts, reserved, "editing" ) == LayoutNameProblem.Reserved && NamedLayouts.Check( layouts, reserved, "PROOFING DESK" ) == LayoutNameProblem.Taken
                    && NamedLayouts.Check( layouts, reserved, "proofing desk", "Proofing desk" ) == LayoutNameProblem.None && NamedLayouts.Check( layouts, reserved, "New" ) == LayoutNameProblem.None,
                    "A layout name was checked wrongly" );

                var replaced = NamedLayouts.Save( layouts, "proofing DESK", WorkspaceLayoutKind.Compare, new() );
                Check( replaced is [ { Name: "proofing DESK", Kind: WorkspaceLayoutKind.Compare }, _ ] && layouts is [ _,
                { Kind: WorkspaceLayoutKind.Edit } ],
                    "Saving an existing name did not replace exactly that layout in a new list" );
                var copied = NamedLayouts.Duplicate( NamedLayouts.Duplicate( layouts, reserved, "Proofing desk" ), reserved, "Proofing desk" );
                Check( copied.Select( layout => layout.Name ).SequenceEqual( [ "Wide compare", "Proofing desk", "Proofing desk (3)", "Proofing desk (2)" ] ) && copied[ 2 ].Preset.InspectorHidden,
                    "Duplicates did not get the first free numbered name: " + string.Join( ", ", copied.Select( layout => layout.Name ) ) );
                var renamed = NamedLayouts.Rename( copied, "proofing desk (2)", " Evening " );
                Check( NamedLayouts.Find( renamed, "evening" ) is { Kind: WorkspaceLayoutKind.Edit } && NamedLayouts.Delete( renamed, "EVENING" ).Length == 3 && NamedLayouts.Find( renamed, "missing" ) is null,
                    "Rename, find or delete ignored the name rules" );

                NamedWorkspaceLayout[] stored =
                [
                    new()
                    {
                        Name = "  ", Kind = WorkspaceLayoutKind.Edit
                    },
                    new()
                    {
                        Name = "Reading", Kind = WorkspaceLayoutKind.Edit
                    },
                    new()
                    {
                        Name = "Kept", Kind = WorkspaceLayoutKind.Edit, Preset = new()
                        {
                            Version = 0, InspectorHidden = true
                        }
                    },
                    new()
                    {
                        Name = "kept", Kind = WorkspaceLayoutKind.Compare
                    },
                    new()
                    {
                        Name = "Unknown kind", Kind = ( WorkspaceLayoutKind ) 42
                    },
                    new()
                    {
                        Name = "Odd sizes", Kind = WorkspaceLayoutKind.Compare, Preset = new()
                        {
                            Tools = new()
                            {
                                NavigatorWidth = double.NaN, BottomHeight = 9999
                            }
                        }
                    }
                ];
                // The store reads entry by entry: a null or unreadable entry is dropped and the others are kept.
                var entries = System.Text.Json.JsonSerializer.Deserialize<NamedWorkspaceLayout[]>( """[ null, { "Name": null }, { "Name": "Kept", "Kind": 0, "Extra": 1 }, { "Name": "Other" } ]""",
                    SavedEntries.ForEntries<NamedWorkspaceLayout>() );
                Check( entries is [ { Name: "Kept" }, { Name: "Other" } ], "The stored layouts did not keep exactly the readable entries" );
                var read = NamedLayouts.Normalize( stored, reserved );
                Check( read.Select( layout => layout.Name ).SequenceEqual( [ "Kept", "Odd sizes" ] ), "Damaged, reserved, duplicate or unknown entries were kept: " + string.Join( ", ", read.Select( layout => layout.Name ) ) );
                Check( read[ 0 ].Preset is { InspectorHidden: false, Version: WorkspaceLayoutPreset.CurrentVersion }, "A layout of an older version was not reset to the defaults of its kind" );
                Check( read[ 1 ].Preset.Tools is { NavigatorWidth: WorkspaceToolLayout.DefaultNavigatorWidth, BottomHeight: < 9999 }, "Unusable sizes were kept" );
                Check( NamedLayouts.Normalize( null, reserved ).IsEmpty && NamedLayouts.Normalize( Enumerable.Repeat( new NamedWorkspaceLayout
                {
                    Name = "Same",
                    Kind = WorkspaceLayoutKind.Edit
                }, 3 ), reserved ).Length == 1 );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Source column weights and explicit Inspector hiding persist with conservative layout defaults",
            async () =>
            {
                var book = await Html( "<p>Layout preferences do not change book content.</p>" ).ConfigureAwait( false );
                var saved = new WorkspaceState
                {
                    InspectorHidden = true,
                    EditingArrangement = EditingArrangement.Proofreading,
                    TwoWayPaneWeights = [ 2, 3 ],
                    ThreeWayPaneWeights = [ 1, 2, 3 ]
                };
                var clean = WorkspaceState.Restore( saved, null, book, false );
                Check( clean.EditingArrangement == EditingArrangement.Proofreading && WorkspaceState.Restore( new()
                {
                    EditingArrangement = ( EditingArrangement ) 99
                }, null, book, false ).EditingArrangement == EditingArrangement.Editing, "The editing arrangement was not kept or an unknown one was accepted" );
                Check( clean.InspectorHidden && Math.Abs( clean.TwoWayPaneWeights[ 0 ] - .4 ) < 1e-9 && Math.Abs( clean.ThreeWayPaneWeights[ 2 ] - .5 ) < 1e-9 );
                var project = new ReviewProject
                {
                    After = book,
                    Workspace = clean
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    Check( loaded.Workspace.EditingArrangement == EditingArrangement.Proofreading, "The editing arrangement did not survive the project file" );
                    Check( loaded.Workspace.InspectorHidden && loaded.Workspace.TwoWayPaneWeights.SequenceEqual( clean.TwoWayPaneWeights ) && loaded.Workspace.ThreeWayPaneWeights.SequenceEqual( clean.ThreeWayPaneWeights ) );
                    saved.TwoWayPaneWeights = [ double.NaN, 1 ];
                    saved.ThreeWayPaneWeights = [ 0, - 1, 2 ];
                    clean = WorkspaceState.Restore( saved, null, book, false );
                    Check( clean.TwoWayPaneWeights.SequenceEqual( new[] { .5, .5 } ) && clean.ThreeWayPaneWeights.All( v => Math.Abs( v - 1d / 3 ) < 1e-9 ) );
                    saved.TwoWayPaneWeights = null!;
                    saved.ThreeWayPaneWeights = [ 1 ];
                    clean = WorkspaceState.Restore( saved, null, book, false );
                    Check( clean.SourcePaneWeights( 2 ).All( v => v == .5 ) && clean.SourcePaneWeights( 1 ).Single() == 1 );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        await Test( "Loose text outside Design blocks and blocks without compared text still synchronize to the nearest compared text",
            async () =>
            {
                var original = await Book.LoadBytesAsync( "loose.html",
                    System.Text.Encoding.UTF8.GetBytes( "<html><body><p>Alpha beta gamma.</p>Loose delta epsilon zeta.<p>Eta theta iota.</p></body></html>" ) ).ConfigureAwait( false );
                var revision = await ChapterBook( ( "one.xhtml",
                    "<p>Alpha beta gamma.</p><aside id='n1' role='doc-footnote'><p>A shown note.</p></aside><p>Delta epsilon zeta.</p><p>Eta theta iota.</p>" ) ).ConfigureAwait( false );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );
                var loose = map.ProjectionText( BookSide.Original )!.IndexOf( "epsilon", StringComparison.Ordinal );
                Check( map.LocationAt( BookSide.Original, loose )?.Location is { BlockIndex: 1, Path: "loose.html" },
                    "Loose text did not resolve to the nearest Design block" );
                var note = map.Map( new( BookSide.Revision, "one.xhtml" )
                {
                    BlockIndex = 1
                }, BookSide.Original );
                Check( note?.Location is { BlockIndex: 0 or 1 }, $"A shown footnote did not synchronize to the nearest compared text: {note?.Location}" );
            } ).ConfigureAwait( false );

        // Issue #132 (FLOW-12): heading, ID, page and change navigation work in every layout and scope; this protects
        // auxiliary documents and repeated page labels without IDs outside the lexical comparison.
        await Test( "Auxiliary source navigation resolves its own blocks and repeated no-ID page labels outside lexical comparison",
            () =>
            {
                const string auxiliary = "<html><head><title>Auxiliary</title></head><body><h1 id='heading'>Appendix</h1><p id='text'><span role='doc-pagebreak' aria-label='iv'></span>First text. <span role='doc-pagebreak' aria-label='ix'></span>Later text.</p></body></html>";
                var input = new NavigationInput( "auxiliary", [ new( "main.xhtml", "<html><head><title>Main</title></head><body><p>Main spine.</p></body></html>", true ), new( "aux.xhtml", auxiliary, false ) ], new Dictionary<string, ImmutableArray<byte>>() );
                using var map = new NavigationMap( null, input );
                var offset = auxiliary.LastIndexOf( "<span", StringComparison.Ordinal );
                var location = new DocumentLocation( BookSide.Revision, "aux.xhtml" )
                {
                    SourceOffset = offset
                };
                Check( map.Map( location, BookSide.Revision )?.Location is { Path: "aux.xhtml", BlockIndex: 1, TextOffset: 12 } );
                Check( map.SourcePageAt( location ) is { Label: "ix", Document: "aux.xhtml", SourceOffset: not null } );
                Check( map.Map( new( BookSide.Revision, "aux.xhtml", "heading" ), BookSide.Revision )?.Location is { BlockIndex: 0 } );
                Check( map.Map( new( BookSide.Revision, "aux.xhtml", "missing" ), BookSide.Revision ) is null && map.Map( location, BookSide.Original ) is null );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Document reading geometry normalizes and persists independently for each source",
            async () =>
            {
                var book = await Html( "<p>Reading preferences preserve source content.</p>" ).ConfigureAwait( false );
                var workspace = new WorkspaceState();
                workspace.Presentations[ BookSide.Revision ] = new()
                {
                    Width = 960,
                    Height = 1200,
                    Left = 60,
                    Right = 70,
                    Top = 40,
                    Bottom = 50,
                    FitToPane = false
                };
                var project = new ReviewProject
                {
                    After = book,
                    Workspace = workspace
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    var paper = loaded.Workspace.PresentationFor( BookSide.Revision );
                    Check( paper is { Width: 960, Height: 1200, Left: 60, Right: 70, Top: 40, Bottom: 50, FitToPane: false } );
                    Check( loaded.Workspace.PresentationFor( BookSide.Original ) is { Width: 740, Left: 25, FitToPane: true } );
                    var bad = DocumentPresentation.Normalize( new()
                    {
                        Width = double.NaN,
                        Height = - 1,
                        Left = double.PositiveInfinity,
                        Right = 9999,
                        Top = - 5
                    } );
                    Check( bad is { Width: 740, Height: 240, Left: 25, Right: 222, Top: 0 } );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        await Test( "Code appearance and Split orientation persist independently of reading zoom",
            async () =>
            {
                var book = await Html( "<p>Code view settings are not book content.</p>" ).ConfigureAwait( false );
                var state = new WorkspaceState();
                var view = state.ViewFor( BookSide.Revision, book.Documents[ 0 ].Path );
                state.GroupChangesByFile = true;
                view.SourceFontSize = 21;
                view.SourceZoom = 1.7;
                view.Zoom = 1.2;
                state.StackedSplits[ BookSide.Revision ] = true;
                var project = new ReviewProject
                {
                    After = book,
                    Workspace = state
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    var restored = loaded.Workspace.ViewFor( BookSide.Revision, book.Documents[ 0 ].Path );
                    Check( loaded.Workspace.GroupChangesByFile && restored is { SourceFontSize: 21, SourceZoom: 1.7, Zoom: 1.2 } && loaded.Workspace.StackedSplits[ BookSide.Revision ] );
                    view.SourceZoom = double.NaN;
                    Check( WorkspaceState.Restore( state, null, book, false ).ViewFor( BookSide.Revision, book.Documents[ 0 ].Path ).SourceZoom == 1 );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
    }

    private static Task<Book> MultiDocumentFixture( params ( string Path, string Body )[] chapters )
    {
        using var memory = new MemoryStream();
        using ( var zip = new ZipArchive( memory, ZipArchiveMode.Create, leaveOpen: true ) )
        {
            void Entry( string path, string data )
            {
                using var writer = new StreamWriter( zip.CreateEntry( path ).Open() );
                writer.Write( data );
            }
            Entry( "META-INF/container.xml", "<container><rootfile full-path='book.opf'/></container>" );
            var manifest = string.Concat( chapters.Select( ( chapter, index ) => $"<item id='chapter{index}' href='{chapter.Path}' media-type='application/xhtml+xml'/>" ) );
            var spine = string.Concat( chapters.Select( ( _, index ) => $"<itemref idref='chapter{index}'/>" ) );
            Entry( "book.opf", $"<package><manifest>{manifest}</manifest><spine>{spine}</spine></package>" );
            foreach ( var ( path, body ) in chapters )
            {
                Entry( path, $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Test</title></head><body>{body}</body></html>" );
            }
        }
        return Book.LoadBytesAsync( "navigation.epub", memory.ToArray() );
    }
}
