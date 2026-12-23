using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // #667. Workspace round trips use the same revision and document view.
    private static async Task<( Book Book, ReviewProject Project, DocumentViewState View )> RevisionWorkspaceAsync()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var project = new ReviewProject
        {
            After = book
        };
        return ( book, project, project.Workspace.ViewFor( BookSide.Revision, "book.xhtml" ) );
    }

    [ Fact( DisplayName = "Source overview preferences persist by source and resource and default off in older workspace JSON" ) ]
    public async Task SourceOverview()
    {
        var before = await Html( "<p>Original</p>" );
        var after = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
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
            var loaded = await ReopenAtAsync( project, path, TestContext.Current.CancellationToken );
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

    [ Fact( DisplayName = "Portable workspace preserves reverse selections and sanitizes malformed selection locations" ) ]
    public async Task PortableWorkspace()
    {
        var ( book, project, view ) = await RevisionWorkspaceAsync();
        view.Selection = new( new( BookSide.Revision, "book.xhtml" )
        {
            SourceOffset = 120
        }, new( BookSide.Revision, "book.xhtml" )
        {
            SourceOffset = 100
        } );
        view.Position = view.Selection.Active;
        await WithReopenedProjectAsync( project,
            loaded =>
        {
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
        },
            TestContext.Current.CancellationToken );
    }

    [ Fact( DisplayName = "Reading and PDF view preferences restore safely and replacing one book retains its peer" ) ]
    public async Task ReadingAndPdfLocations()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Original, await LoadSourceSample( "original.html", TestContext.Current.CancellationToken ) );
        session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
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
        session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
        Assert.True( ReferenceEquals( original, session.Workspace.ViewFor( BookSide.Original, "original.html" ) )
            && !session.Workspace.Documents.ContainsKey( "Revision:book.xhtml" )
            && session.Workspace.ReadingResources[ BookSide.Original ] == "original.html" );
    }

    [ Fact( DisplayName = "Synchronization groups persist every pair and migrate legacy preferences" ) ]
    public async Task SyncNavigation()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        await WithTemporaryProjectAsync( async path =>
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
                var loaded = await ReopenAtAsync( project, path, TestContext.Current.CancellationToken );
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
        } );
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

    [ Fact( DisplayName = "Split scroll settings and separate viewport anchors persist and sanitize safely" ) ]
    public async Task SplitScrollSettings()
    {
        var ( book, project, view ) = await RevisionWorkspaceAsync();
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
        await WithReopenedProjectAsync( project,
            loaded =>
        {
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
        },
            TestContext.Current.CancellationToken );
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
        await WithReopenedProjectAsync( project,
            loaded =>
        {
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
        },
            TestContext.Current.CancellationToken );
    }

    // #434 ("Preserve semantic anchor, reading direction, progress and viewport across resize, font, zoom, orientation, transitions"): reading columns return with the
    // whole band of the place, or exactly where the reader scrolled to between two bands. A project that says neither has only whole bands.
    [ Fact( DisplayName = "The place in reading columns returns from a project as a whole band or as the reader scrolled it" ) ]
    public async Task ColumnReadingPlace()
    {
        var book = await Html( "<p>One</p><p>Two</p><p>Three</p>" );
        var path = book.Documents[ 0 ].Path;
        var workspace = new WorkspaceState
        {
            Presentations =
            {
                [ BookSide.Revision ] = new()
                {
                    Columns = DocumentPresentation.MaximumColumns,
                    ColumnsBreakAtPages = true
                }
            }
        };
        var place = new ReadingPosition( new( BookSide.Revision, path )
        {
            BlockIndex = 1
        }, .25 );
        foreach ( var scrolled in new[] { true, false } )
        {
            workspace.ViewFor( BookSide.Revision, path ).Reading = place with
            {
                OffBand = scrolled
            };
            await WithReopenedProjectAsync( new ReviewProject
            {
                After = book,
                Workspace = workspace
            },
                loaded =>
            {
                Assert.True( loaded.Workspace.PresentationFor( BookSide.Revision ) is { Columns: DocumentPresentation.MaximumColumns, ColumnsBreakAtPages: true } );
                Assert.True( loaded.Workspace.PresentationFor( BookSide.Original ) is { Columns: 1, ColumnsBreakAtPages: false } );
                var restored = loaded.Workspace.ViewFor( BookSide.Revision, path ).Reading;
                Assert.True( restored is { Fraction: .25, Location.BlockIndex: 1 } && restored.OffBand == scrolled );
            },
                TestContext.Current.CancellationToken );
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
        await WithReopenedProjectAsync( project,
            loaded =>
        {
            var restored = loaded.Workspace.ViewFor( BookSide.Revision, book.Documents[ 0 ].Path );
            Assert.True( loaded.Workspace.GroupChangesByFile
                && restored is { SourceFontSize: 21, SourceZoom: 1.7, Zoom: 1.2 }
                && loaded.Workspace.StackedSplits[ BookSide.Revision ] );
            view.SourceZoom = double.NaN;
            Assert.Equal( 1, WorkspaceState.Restore( state, null, book, false ).ViewFor( BookSide.Revision, book.Documents[ 0 ].Path ).SourceZoom );
        },
            TestContext.Current.CancellationToken );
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
        await WithReopenedProjectAsync( project,
            loaded =>
        {
            var persisted = loaded.Workspace;
            Assert.Equal( EditingArrangement.Proofreading, persisted.EditingArrangement );
            Assert.True( persisted.InspectorHidden );
            Assert.True( persisted.TwoWayPaneWeights.SequenceEqual( clean.TwoWayPaneWeights ) );
            Assert.True( persisted.ThreeWayPaneWeights.SequenceEqual( clean.ThreeWayPaneWeights ) );
        },
            TestContext.Current.CancellationToken );

        saved.TwoWayPaneWeights = [ double.NaN, 1 ];
        saved.ThreeWayPaneWeights = [ 0, - 1, 2 ];
        var invalid = WorkspaceState.Restore( saved, null, book, false );
        Assert.True( invalid.TwoWayPaneWeights.SequenceEqual( new[] { .5, .5 } ) && invalid.ThreeWayPaneWeights.All( v => Math.Abs( v - 1d / 3 ) < 1e-9 ) );
        saved.TwoWayPaneWeights = null!;
        saved.ThreeWayPaneWeights = [ 1 ];
        var missing = WorkspaceState.Restore( saved, null, book, false );
        Assert.True( missing.SourcePaneWeights( 2 ).All( v => v == .5 ) && missing.SourcePaneWeights( 1 ).Single() == 1 );
    }
}
