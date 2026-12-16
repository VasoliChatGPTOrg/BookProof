using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task NavigationAndValidation()
    {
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
            } );
        await Test( "Source overview preferences persist by source and resource and default off in older workspace JSON",
            async () =>
            {
                var before = await Html( "<p>Original</p>" );
                var after = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ) );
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
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.Workspace.ViewFor( BookSide.Original, before.Documents[ 0 ].Path ).ShowSourceOverview && loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" ).ShowSourceOverview );
                    Check( bytes.All( item => loaded.After!.Resources[ item.Key ].SequenceEqual( item.Value ) ) && !loaded.Workspace.ViewFor( BookSide.Revision, "nav.xhtml" ).ShowSourceOverview );
                    var json = JsonNode.Parse( JsonSerializer.Serialize( loaded.Workspace, WorkspaceJson ) )!;
                    foreach ( var entry in json[ "Documents" ]!.AsObject() )
                    {
                        entry.Value!.AsObject().Remove( "ShowSourceOverview" );
                    }

                    var legacy = JsonSerializer.Deserialize( json.ToJsonString(), WorkspaceJson );
                    var restored = WorkspaceState.Restore( legacy, before, after, false );
                    Check( restored.Documents.Values.All( view => !view.ShowSourceOverview ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        await Test( "Incomplete validation profiles fail explicitly instead of producing successful counters",
            async () =>
            {
                var book = await Html( "<p>Validate</p>" );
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
            } );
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
            } );
        await Test( "Portable workspace preserves reverse selections and sanitizes malformed selection locations",
            async () =>
            {
                var book = await Sample( "revision.epub" );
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
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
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
            } );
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
            } );
        await Test( "Reading and PDF view preferences restore safely and replacing one book retains its peer",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Original, await Sample( "original.html" ) );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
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
                Check( restored.ViewFor( BookSide.Revision, "book.xhtml" ).Reading is { Fraction: 0, Location.BlockIndex: null } && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SourceHorizontalOffset == 0 );
                Check( restored.PdfView is { Zoom: 1, ViewportX: 0, ViewportY: 0, Page: 1 } && restored.ReadingResources[ BookSide.Original ] == "original.html" );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                Check( ReferenceEquals( original, session.Workspace.ViewFor( BookSide.Original, "original.html" ) ) && !session.Workspace.Documents.ContainsKey( "Revision:book.xhtml" ) && session.Workspace.ReadingResources[ BookSide.Original ] == "original.html" );
            } );
        await Test( "Synchronization groups persist every pair and migrate legacy preferences",
            async () =>
            {
                var book = await Sample( "revision.epub" );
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
                            After = book,
                            Workspace =
                            {
                                SyncGroup = group
                            }
                        };
                        await project.SaveAsync( path );
                        var loaded = await ReviewProject.LoadAsync( path );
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
            } );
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
            } );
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
            } );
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
            } );
        await Test( "Split scroll settings and separate viewport anchors persist and sanitize safely",
            async () =>
            {
                var book = await Sample( "revision.epub" );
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
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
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
                    Check( clean.ViewFor( BookSide.Revision, "book.xhtml" ).CodeReading is { Fraction: 0, Location.BlockIndex: null } && clean.ViewFor( BookSide.Revision, "book.xhtml" ).DesignReading?.Fraction == 0 );
                    Check( !clean.CodeReadingResources.ContainsKey( BookSide.Original ) && new WorkspaceState().IsSplitScrollLinked( BookSide.Revision ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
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
            } );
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
                Check( mapping.Describe( pages[ 2 ], pages ) is { PdfPage: 9, AnchorMarker.Key: "a#second" } );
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
            } );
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
                var entries = JsonSerializer.Deserialize( """[ null, { "Name": null }, { "Name": "Kept", "Kind": 0, "Extra": 1 }, { "Name": "Other" } ]""",
                    SavedEntries.ForEntries<NamedWorkspaceLayout>( FixtureJson.Default.Options ).GetTypeInfo<NamedWorkspaceLayout[]>() );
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
            } );
        await Test( "Source column weights and explicit Inspector hiding persist with conservative layout defaults",
            async () =>
            {
                var book = await Html( "<p>Layout preferences do not change book content.</p>" );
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
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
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
            } );

        await Test( "Document reading geometry normalizes and persists independently for each source",
            async () =>
            {
                var book = await Html( "<p>Reading preferences preserve source content.</p>" );
                var workspace = new WorkspaceState
                {
                    Presentations =
                    {
                        [ BookSide.Revision ] = new()
                        {
                            Width = 960,
                            Height = 1200,
                            Left = 60,
                            Right = 70,
                            Top = 40,
                            Bottom = 50,
                            FitToPane = false
                        }
                    }
                };
                var project = new ReviewProject
                {
                    After = book,
                    Workspace = workspace
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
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
            } );
        await Test( "Code appearance and Split orientation persist independently of reading zoom",
            async () =>
            {
                var book = await Html( "<p>Code view settings are not book content.</p>" );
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
                    await project.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    var restored = loaded.Workspace.ViewFor( BookSide.Revision, book.Documents[ 0 ].Path );
                    Check( loaded.Workspace.GroupChangesByFile && restored is { SourceFontSize: 21, SourceZoom: 1.7, Zoom: 1.2 } && loaded.Workspace.StackedSplits[ BookSide.Revision ] );
                    view.SourceZoom = double.NaN;
                    Check( WorkspaceState.Restore( state, null, book, false ).ViewFor( BookSide.Revision, book.Documents[ 0 ].Path ).SourceZoom == 1 );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
    }
}
