using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // Issue #109 (EPUB-02): selecting a heading or ID navigates to its actual location; this protects duplicate
    // headings, inline IDs and containers without inventing hidden blocks.
    [ Fact( DisplayName = "Design anchors resolve exact duplicate headings, inline IDs and containers without inventing hidden blocks" ) ]
    public void DesignAnchors()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Anchors</title></head><body><section id='chapter'><h1 id='duplicate'>Title</h1><p>Inline <span id='inline'>anchor</span>.</p><h2 id='duplicate'>Title</h2><div hidden='hidden'><p id='hidden'>Hidden</p></div></section></body></html>";
        using var model = new DesignDocument( source );
        Assert.Equal( 2, model.BlockAtAnchor( "duplicate", source.IndexOf( "<h2", StringComparison.Ordinal ) ) );
        Assert.True( model.BlockAtAnchor( "inline", null ) == 1 && model.BlockAtAnchor( "chapter", null ) == 0 );
        Assert.True( model.BlockAtAnchor( "hidden", null ) is null && model.BlockAtAnchor( "missing", null ) is null );
    }

    [ Fact( DisplayName = "Source overview preferences persist by source and resource and default off in older workspace JSON" ) ]
    public async Task SourceOverview()
    {
        var before = await Html( "<p>Original</p>" );
        var after = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ), ct: TestContext.Current.CancellationToken );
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( loaded.Workspace.ViewFor( BookSide.Original, before.Documents[ 0 ].Path ).ShowSourceOverview
                && loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" ).ShowSourceOverview );
            Assert.True( bytes.All( item => loaded.After!.Resources[ item.Key ].SequenceEqual( item.Value ) )
                && !loaded.Workspace.ViewFor( BookSide.Revision, "nav.xhtml" ).ShowSourceOverview );
            var json = JsonNode.Parse( JsonSerializer.Serialize( loaded.Workspace, WorkspaceJson ) )!;
            foreach ( var entry in json[ "Documents" ]!.AsObject() )
            {
                entry.Value!.AsObject().Remove( "ShowSourceOverview" );
            }

            var legacy = JsonSerializer.Deserialize( json.ToJsonString(), WorkspaceJson );
            var restored = WorkspaceState.Restore( legacy, before, after, false );
            Assert.True( restored.Documents.Values.All( view => !view.ShowSourceOverview ) );
        }
        finally
        {
            File.Delete( path );
        }
    }

    [ Fact( DisplayName = "Incomplete validation profiles fail explicitly instead of producing successful counters" ) ]
    public async Task IncompleteValidation()
    {
        var book = await Html( "<p>Validate</p>" );
        var profile = new ValidationProfile
        {
            AllowedElements = null!
        };
        var rejected = false;
        try
        {
            Inspector.Inspect( book, profile, cancellationToken: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException ex )
        {
            rejected = ex.Message.Contains( "AllowedElements" );
        }

        Assert.True( rejected );
        Assert.True( Inspector.Inspect( book, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken ).All( r => r.Severity != "Error" ) );
    }

    // Issue #112 (MODE-05): a location holds the source, resource, element and text offset and the selection
    // direction; this protects those parts instead of lines or pixels.
    [ Fact( DisplayName = "Document locations retain semantic offsets, source positions and directional selection" ) ]
    public void DocumentLocationMapping()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Positions</title></head><body><p id='p'>A &amp; <em>😀 Ж</em> tail.</p><p>Second.</p></body></html>";
        using var model = new DesignDocument( source );
        var offset = source.IndexOf( "Ж", StringComparison.Ordinal ) + 1;
        var active = model.LocationAtSource( BookSide.Original, "text.xhtml", offset );
        Assert.True( active is { Side: BookSide.Original, Path: "text.xhtml", ElementId: "p", BlockIndex: 0 }
            && active.SourceOffset == offset
            && active.TextOffset == "A & 😀 Ж".Length );
        var anchor = model.LocationAtSource( BookSide.Original, "text.xhtml", source.IndexOf( "tail", StringComparison.Ordinal ) + 4 );
        Assert.True( new DocumentSelection( anchor, active ).Direction == SelectionDirection.Backward
            && new DocumentSelection( active, anchor ).Direction == SelectionDirection.Forward );
        Assert.Equal( SelectionDirection.None, new DocumentSelection( active, active ).Direction );
        var second = model.LocationAtSource( BookSide.Revision, "text.xhtml", source.IndexOf( "Second", StringComparison.Ordinal ) + 3 );
        Assert.True( second is { BlockIndex: 1, ElementId: null, TextOffset: 3 } );
        Assert.True( model.LocationAtSource( BookSide.Original, "text.xhtml", 0 ) is { SourceOffset: 0, BlockIndex: null } );
    }

    [ Fact( DisplayName = "Portable workspace preserves reverse selections and sanitizes malformed selection locations" ) ]
    public async Task PortableWorkspace()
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var restored = loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
            Assert.True( restored is { Selection: { Direction: SelectionDirection.Backward, Anchor.SourceOffset: 120, Active.SourceOffset: 100 }, SelectionStart: 100, SelectionEnd: 120 } );
            Assert.True( book.Resources.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            view.Selection = new( null!, new( BookSide.Original, "missing.xhtml" ) );
            view.SelectionStart = 10;
            view.SelectionEnd = 15;
            view.Position = new( BookSide.Revision, "book.xhtml" )
            {
                SourceOffset = 10,
                BlockIndex = int.MaxValue
            };
            var clean = WorkspaceState.Restore( project.Workspace, null, book, false ).ViewFor( BookSide.Revision, "book.xhtml" );
            Assert.True( clean.Selection is { Direction: SelectionDirection.Backward, Anchor.SourceOffset: 15, Active.SourceOffset: 10 }
                && clean.Position?.BlockIndex is null );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // Issue #113 (MODE-06): changing views keeps the selection and reading location; this protects semantic
    // locations that resolve back to entity-aware source boundaries, including in original HTML.
    [ Fact( DisplayName = "Semantic locations resolve back to entity-aware source boundaries including original HTML" ) ]
    public void SemanticLocations()
    {
        const string source = "<html><head><title>Positions</title></head><body><p id='p'>A &amp; <em data-x='a>b'>😀 Ж</em> tail.<br>End.</p></body></html>";
        using var model = new DesignDocument( source );
        foreach ( var textOffset in new[] { 0, 4, 6, 8 }

        )
        {
            var location = new DocumentLocation( BookSide.Original, "original.html", "p", textOffset )
            {
                BlockIndex = 0
            };
            var resolved = model.SourceOffsetAtLocation( location );
            Assert.True( resolved is not null && model.LocationAtSource( BookSide.Original, "original.html", resolved.Value ).TextOffset == textOffset );
        }

        var raw = source.IndexOf( "a>b", StringComparison.Ordinal ) + 1;
        var exact = model.LocationAtSource( BookSide.Original, "original.html", raw );
        Assert.True( model.SourceOffsetAtLocation( exact ) == raw
            && model.SourceOffsetAtLocation( new( BookSide.Original, "original.html", "missing" ) ) is null );
    }

    [ Fact( DisplayName = "Reading and PDF view preferences restore safely and replacing one book retains its peer" ) ]
    public async Task ReadingAndPdfLocations()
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
        Assert.True( restored.ViewFor( BookSide.Revision, "book.xhtml" ).Reading is { Fraction: 0, Location.BlockIndex: null }
            && restored.ViewFor( BookSide.Revision, "book.xhtml" ).SourceHorizontalOffset == 0 );
        Assert.True( restored.PdfView is { Zoom: 1, ViewportX: 0, ViewportY: 0, Page: 1 }
            && restored.ReadingResources[ BookSide.Original ] == "original.html" );
        session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
        Assert.True( ReferenceEquals( original, session.Workspace.ViewFor( BookSide.Original, "original.html" ) )
            && !session.Workspace.Documents.ContainsKey( "Revision:book.xhtml" )
            && session.Workspace.ReadingResources[ BookSide.Original ] == "original.html" );
    }

    [ Fact( DisplayName = "Synchronization groups persist every pair and migrate legacy preferences" ) ]
    public async Task SyncNavigation()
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
            }

            )
            {
                var project = new ReviewProject
                {
                    After = book,
                    Workspace =
                    {
                        SyncGroup = group
                    }
                };
                await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
                var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
                Assert.True( loaded.Workspace.EffectiveSyncGroup == group );
                Assert.True( WorkspaceState.Restore( loaded.Workspace, null, book, false ).EffectiveSyncGroup == group );
            }

            Assert.Equal( SyncPanes.Books, WorkspaceState.Restore( new()
            {
                FollowPdf = false
            }, null, book, false ).EffectiveSyncGroup );
            Assert.Equal( SyncPanes.All, WorkspaceState.Restore( new()
            {
                SyncGroup = ( SyncPanes ) 99
            }, null, book, false ).EffectiveSyncGroup );
        }
        finally
        {
            File.Delete( path );
        }
    }

    [ Fact( DisplayName = "Synchronization mode copies safely and migrates an unlocked legacy workspace" ) ]
    public void SyncScrolling()
    {
        Assert.Equal( SynchronizationMode.Manual, WorkspaceState.Restore( new()
        {
            SyncScrolling = false
        }, null, null, false ).EffectiveSyncMode );
        Assert.Equal( SynchronizationMode.Manual, WorkspaceState.Restore( new()
        {
            SyncMode = SynchronizationMode.Manual
        }, null, null, false ).EffectiveSyncMode );
        Assert.Equal( SynchronizationMode.Locked, WorkspaceState.Restore( new()
        {
            SyncMode = ( SynchronizationMode ) 99
        }, null, null, false ).EffectiveSyncMode );
    }

    // Issue #120 (CODE-12): a source element selection maps to its Design element and DOM inspection; this protects
    // inline IDs and the exact enclosing tag ranges.
    [ Fact( DisplayName = "Source element inspection resolves inline IDs and exact enclosing tag ranges" ) ]
    public void ElementIdentity()
    {
        const string source = "<html><head><title>Elements</title></head><body><p id='p'>A <span id='inline' style='color:blue'>word <em>inside</em></span> tail.</p></body></html>";
        using var model = new DesignDocument( source );
        Assert.Equal( "inline", model.ElementAtSourceOffset( source.IndexOf( "word", StringComparison.Ordinal ) )?.Id );
        Assert.Equal( "em", model.ElementAtSourceOffset( source.IndexOf( "inside", StringComparison.Ordinal ) )?.LocalName );
        Assert.True( model.ElementAtSourceOffset( source.IndexOf( "tail", StringComparison.Ordinal ) )?.Id == "p" && model.ElementAtSourceOffset( - 1 ) is null );
    }

    // Issue #120 (CODE-12): element selection links source and Design; this protects duplicate block IDs, which use
    // an explicit structural location instead of a guessed ID.
    [ Fact( DisplayName = "Duplicate block IDs use an explicit structural location and never guess an ambiguous ID" ) ]
    public void DuplicateBlocks()
    {
        const string source = "<html><head><title>Duplicates</title></head><body><p id='same'>First</p><p id='same'>Second</p></body></html>";
        using var model = new DesignDocument( source );
        Assert.True( model.SourceOffsetAtLocation( new( BookSide.Revision, "text.xhtml", "same", 3 )
        {
            BlockIndex = 1
        } ) == source.IndexOf( "Second", StringComparison.Ordinal ) + 3 );
        Assert.True( model.SourceOffsetAtLocation( new( BookSide.Revision, "text.xhtml", "same", 3 ) ) is null );
    }

    [ Fact( DisplayName = "Split scroll settings and separate viewport anchors persist and sanitize safely" ) ]
    public async Task SplitScrollSettings()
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var restored = loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
            Assert.True( !loaded.Workspace.IsSplitScrollLinked( BookSide.Revision ) && !loaded.Workspace.IsSplitScrollLinked( BookSide.Original ) );
            Assert.True( restored.CodeReading?.Location.BlockIndex == 1
                && restored.DesignReading?.Location.BlockIndex == 2
                && restored.DesignReading.Fraction == .6 );
            Assert.True( loaded.Workspace.CodeReadingResources[ BookSide.Revision ] == "book.xhtml"
                && loaded.Workspace.DesignReadingResources[ BookSide.Revision ] == "book.xhtml" );
            view.CodeReading = new( new( BookSide.Revision, "book.xhtml" )
            {
                BlockIndex = int.MaxValue
            }, double.NaN );
            view.DesignReading = new( new( BookSide.Revision, "book.xhtml" ), double.PositiveInfinity );
            project.Workspace.CodeReadingResources[ BookSide.Original ] = "missing.xhtml";
            var clean = WorkspaceState.Restore( project.Workspace, null, book, false );
            Assert.True( clean.ViewFor( BookSide.Revision, "book.xhtml" ).CodeReading is { Fraction: 0, Location.BlockIndex: null }
                && clean.ViewFor( BookSide.Revision, "book.xhtml" ).DesignReading?.Fraction == 0 );
            Assert.True( !clean.CodeReadingResources.ContainsKey( BookSide.Original ) && new WorkspaceState().IsSplitScrollLinked( BookSide.Revision ) );
        }
        finally
        {
            File.Delete( path );
        }
    }

    [ Fact( DisplayName = "PDF mapping exposes exact numeric ordinal and unresolved provenance without inventing identities" ) ]
    public void PdfMappingExposure()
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
        Assert.True( offset is { PdfPage: 12, Basis: PageMappingBasis.Offset, Anchor: null, Problem: null } );
        mapping.Calibrate( pages[ 0 ], 3 );
        var direct = mapping.Describe( pages[ 0 ], pages );
        var numeric = mapping.Describe( pages[ 1 ], pages );
        var ordinal = mapping.Describe( pages[ 2 ], pages );
        Assert.True( direct is { PdfPage: 3, Basis: PageMappingBasis.ExplicitAnchor } && direct.AnchorMarker == pages[ 0 ] );
        Assert.Equal( 3, mapping.Resolve( pages[ 0 ], [ .. pages, pages[ 0 ] with
        {
            Position = 100
        } ] ) );
        Assert.True( numeric is { PdfPage: 5, Basis: PageMappingBasis.NumericFromAnchor, Anchor.MarkerKey: "a#first" } );
        Assert.True( ordinal is { PdfPage: 5, Basis: PageMappingBasis.OrdinalFromAnchor } && ordinal.AnchorMarker == pages[ 0 ] );
        mapping.Calibrate( pages[ 1 ], 8 );
        Assert.True( mapping.Describe( pages[ 2 ], pages ) is { PdfPage: 9, AnchorMarker.Key: "a#second" } );
        mapping.Anchors.RemoveAll( a => a.MarkerKey == pages[ 1 ].Key );
        Assert.Equal( 5, mapping.Resolve( pages[ 2 ], pages ) );
        mapping.Anchors.Clear();
        Assert.True( mapping.Describe( pages[ 2 ], pages ) is { PdfPage: null, Basis: PageMappingBasis.Unresolved, Problem: not null } );
        var duplicates = new[]
        {
            pages[ 0 ],
            pages[ 0 ] with
            {
                Order = 1
            }
        };
        mapping.Calibrate( pages[ 0 ], 2 );
        Assert.True( mapping.Describe( pages[ 0 ], duplicates ) is { PdfPage: null, Problem: not null } );
        Assert.True( mapping.Describe( pages[ 0 ], [] ) is { PdfPage: null, Problem: not null } );
        mapping.Anchors.Add( new( pages[ 0 ].Key, 3 ) );
        Assert.True( mapping.Describe( pages[ 1 ], pages ) is { PdfPage: null, Problem: not null } );
    }

    [ Fact( DisplayName = "Source column weights and explicit Inspector hiding persist with conservative layout defaults" ) ]
    public async Task SourceColumns()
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
        Assert.True( clean.EditingArrangement == EditingArrangement.Proofreading
            && WorkspaceState.Restore( new()
            {
                EditingArrangement = ( EditingArrangement ) 99
            }, null, book, false ).EditingArrangement == EditingArrangement.Editing, "The editing arrangement was not kept or an unknown one was accepted" );
        Assert.True( clean.InspectorHidden && Math.Abs( clean.TwoWayPaneWeights[ 0 ] - .4 ) < 1e-9 && Math.Abs( clean.ThreeWayPaneWeights[ 2 ] - .5 ) < 1e-9 );
        var project = new ReviewProject
        {
            After = book,
            Workspace = clean
        };
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
        try
        {
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( loaded.Workspace.EditingArrangement == EditingArrangement.Proofreading, "The editing arrangement did not survive the project file" );
            Assert.True( loaded.Workspace.InspectorHidden
                && loaded.Workspace.TwoWayPaneWeights.SequenceEqual( clean.TwoWayPaneWeights )
                && loaded.Workspace.ThreeWayPaneWeights.SequenceEqual( clean.ThreeWayPaneWeights ) );
            saved.TwoWayPaneWeights = [ double.NaN, 1 ];
            saved.ThreeWayPaneWeights = [ 0, - 1, 2 ];
            clean = WorkspaceState.Restore( saved, null, book, false );
            Assert.True( clean.TwoWayPaneWeights.SequenceEqual( new[] { .5, .5 } ) && clean.ThreeWayPaneWeights.All( v => Math.Abs( v - 1d / 3 ) < 1e-9 ) );
            saved.TwoWayPaneWeights = null!;
            saved.ThreeWayPaneWeights = [ 1 ];
            clean = WorkspaceState.Restore( saved, null, book, false );
            Assert.True( clean.SourcePaneWeights( 2 ).All( v => v == .5 ) && clean.SourcePaneWeights( 1 ).Single() == 1 );
        }
        finally
        {
            File.Delete( path );
        }
    }

    [ Fact( DisplayName = "Document reading geometry normalizes and persists independently for each source" ) ]
    public async Task DocumentReadingPosition()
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var paper = loaded.Workspace.PresentationFor( BookSide.Revision );
            Assert.True( paper is { Width: 960, Height: 1200, Left: 60, Right: 70, Top: 40, Bottom: 50, FitToPane: false } );
            Assert.True( loaded.Workspace.PresentationFor( BookSide.Original ) is { Width: 740, Left: 25, FitToPane: true } );
            var bad = DocumentPresentation.Normalize( new()
            {
                Width = double.NaN,
                Height = - 1,
                Left = double.PositiveInfinity,
                Right = 9999,
                Top = - 5
            } );
            Assert.True( bad is { Width: 740, Height: 240, Left: 25, Right: 222, Top: 0 } );
        }
        finally
        {
            File.Delete( path );
        }
    }

    [ Fact( DisplayName = "Code appearance and Split orientation persist independently of reading zoom" ) ]
    public async Task CodeAppearance()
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var restored = loaded.Workspace.ViewFor( BookSide.Revision, book.Documents[ 0 ].Path );
            Assert.True( loaded.Workspace.GroupChangesByFile
                && restored is { SourceFontSize: 21, SourceZoom: 1.7, Zoom: 1.2 }
                && loaded.Workspace.StackedSplits[ BookSide.Revision ] );
            view.SourceZoom = double.NaN;
            Assert.Equal( 1, WorkspaceState.Restore( state, null, book, false ).ViewFor( BookSide.Revision, book.Documents[ 0 ].Path ).SourceZoom );
        }
        finally
        {
            File.Delete( path );
        }
    }
}
