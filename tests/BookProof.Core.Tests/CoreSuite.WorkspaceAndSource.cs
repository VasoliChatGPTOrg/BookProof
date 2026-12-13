using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using Vipl.BookProof.Core.Localization;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task WorkspaceAndSource()
    {
        // #648: the current session may already describe a later edit when its dispatcher runs.
        // Save changes Dirty without advancing the version. Preserve both facts and legacy event counts.
        await Test( "Queued session changes retain the published cause, path, version and save state",
            async () =>
            {
                EditingSession session = new();
                Queue<Action> pending = new();
                List<SessionChangedEventArgs> delivered = [];
                var legacy = 0;
                session.Changed += ( _, _ ) => legacy ++;
                using var observer = session.ObserveChanges( pending.Enqueue, ( current, change ) =>
                {
                    Check( ReferenceEquals( current, session ) );
                    delivered.Add( change );
                } );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                ReplaceRevisionDraftText( session, "book.xhtml", "universal", "revised" );
                var draftVersion = session.ChangeVersion;
                Check( !session.MarkSaved( draftVersion ) );
                await session.ApplyDraftsAsync();
                var committed = session.ChangeVersion;
                Check( session.MarkSaved( committed ) && !session.Dirty );
                Check( pending.Count == 4 && legacy == 4 && delivered.Count == 0 );
                while ( pending.TryDequeue( out var deliver ) )
                {
                    deliver();
                }
                Check( delivered is
                [
                { Kind: SessionChangeKind.BookReplaced, Side: BookSide.Revision },
                { Kind: SessionChangeKind.DraftChanged, Side: BookSide.Revision, Path: "book.xhtml", Dirty: true },
                { Kind: SessionChangeKind.RevisionCommitted, Side: BookSide.Revision, Dirty: true },
                { Kind: SessionChangeKind.Saved, Dirty: false }
                ] );
                Check( delivered[ 1 ].Version == draftVersion && delivered[ 2 ].Version == committed && delivered[ 3 ].Version == committed );
                Check( draftVersion < committed && session.HistoryCount == 1 );
            } );

        // #648 and #639: settings and history notifications must preserve the single document undo stack.
        await Test( "Settings and Undo publish their own session change without an extra transaction",
            async () =>
            {
                EditingSession session = new();
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var buffer = ReplaceRevisionDraftText( session, "book.xhtml", "universal", "updated" );
                var source = buffer.Baseline;
                await session.ApplyDraftsAsync();
                List<SessionChangeKind> changes = [];
                using var observer = session.ObserveChanges( deliver => deliver(), ( _, change ) => changes.Add( change.Kind ) );
                Check( !session.ChangeComparisonOptions( session.Project.Options ) && changes.Count == 0 );
                session.ChangeValidationProfile( session.Project.Profile with
                {
                    AllowInlineStyles = true
                } );
                Check( changes is [ SessionChangeKind.SettingsChanged ] && session.HistoryCount == 1 );
                await session.UndoAsync();
                Check( changes is [ SessionChangeKind.SettingsChanged, SessionChangeKind.HistoryChanged ] );
                Check( session.Project.After!.GetDocumentSource( buffer.Path ) == source );
                Check( session is { CanRedo: true, CanUndo: false } );
            } );

        // #648: removing a listener does not remove work already posted by a background change.
        // The replacement window may even adopt the same editing session during a language change.
        await Test( "Detaching a session observer drops queued updates without interrupting another window",
            async () =>
            {
                EditingSession session = new();
                Queue<Action> pending = new();
                var oldCalls = 0;
                var otherCalls = 0;
                using var old = session.ObserveChanges( pending.Enqueue, _ => oldCalls ++ );
                using var other = session.ObserveChanges( pending.Enqueue, _ => otherCalls ++ );
                await Task.Run( session.Touch );
                Check( pending.Count == 2 && oldCalls == 0 && otherCalls == 0 );
                old.Dispose();
                var adoptedCalls = 0;
                using var adopted = session.ObserveChanges( deliver => deliver(), current =>
                {
                    Check( ReferenceEquals( session, current ) && !current.Dirty );
                    adoptedCalls ++;
                } );
                while ( pending.TryDequeue( out var deliver ) )
                {
                    deliver();
                }
                Check( oldCalls == 0 && adoptedCalls == 0 && otherCalls == 1 );
                session.MarkSaved();
                Check( adoptedCalls == 1 && pending.Count == 1 );
                other.Dispose();
                pending.Dequeue()();
                Check( otherCalls == 1 && oldCalls == 0 );
            } );

        await Test( "Workspace tabs, view preferences and named limits keep one owner and the persisted numeric format",
            async () =>
            {
                foreach ( var ( region, panes ) in new[]
                         {
                             ( ToolDockRegion.Left, Enum.GetValues<NavigatorTool>().Select( WorkspaceTabs.PaneId ).ToArray() ),
                             ( ToolDockRegion.Bottom, Enum.GetValues<BottomTool>().Select( WorkspaceTabs.PaneId ).ToArray() )
                         } )
                {
                    Check( WorkspaceDockingState.Defaults.Where( pane => pane.Region == region && !WorkspaceDockingState.StartsHidden( pane.Id ) ).Select( pane => pane.Id ).SequenceEqual( panes ),
                        region + " tool order diverged from the dock defaults" );
                }

                Check( Enum.GetValues<NavigatorTool>().All( tool => WorkspaceTabs.NavigatorFor( WorkspaceTabs.PaneId( tool ) ) == tool ) && WorkspaceTabs.NavigatorFor( WorkspaceDockingState.FindPane ) is null );
                Check( Enum.GetValues<BottomTool>().All( tool => WorkspaceTabs.BottomFor( WorkspaceTabs.PaneId( tool ) ) == tool ) && WorkspaceTabs.BottomFor( WorkspaceDockingState.BookPane ) is null );
                Check( WorkspaceTabs.DefaultRibbon( WorkMode.Edit ) == StudioRibbonTab.Home && WorkspaceTabs.DefaultRibbon( WorkMode.Compare ) == StudioRibbonTab.Compare );
                Check( WorkspaceTabs.DefaultNavigator( WorkMode.Edit ) == NavigatorTool.Book && WorkspaceTabs.DefaultBottom( WorkMode.Compare ) == BottomTool.Correction );
                Check( WorkspaceTabs.Available( BottomTool.Correction, WorkMode.Edit ) == BottomTool.Validation && WorkspaceTabs.Available( BottomTool.Correction, WorkMode.Compare ) == BottomTool.Correction );
                Check( WorkspaceTabs.Clamp( ( BottomTool ) 99 ) == BottomTool.PdfAlignment && WorkspaceTabs.Clamp( ( StudioRibbonTab ) ( - 3 ) ) == StudioRibbonTab.File );
                Check( WorkspaceState.ForPreview( "split" ).RibbonTab == StudioRibbonTab.Home && WorkspaceState.ForPreview( "pdf" ).RibbonTab == StudioRibbonTab.Compare );

                var json = JsonSerializer.Serialize( new WorkspaceState
                {
                    RibbonTab = StudioRibbonTab.Epub,
                    ToolLayout = new()
                    {
                        NavigatorTab = NavigatorTool.Book,
                        InspectorTab = InspectorTab.Css,
                        ToolTab = BottomTool.Find
                    }
                }, WorkspaceJson );
                Check( json.Contains( "\"RibbonTab\": 5", StringComparison.Ordinal ) && json.Contains( "\"NavigatorTab\": 1", StringComparison.Ordinal ) && json.Contains( "\"InspectorTab\": 2", StringComparison.Ordinal ) && json.Contains( "\"ToolTab\": 2", StringComparison.Ordinal ),
                    "Typed tabs changed the persisted numeric workspace format: " + json );
                var legacy = JsonSerializer.Deserialize( "{\"RibbonTab\": 6, \"ToolLayout\": { \"ToolTab\": 3 } }", WorkspaceJson )!;
                Check( legacy.RibbonTab == StudioRibbonTab.View && legacy.ToolLayout!.ToolTab == BottomTool.PdfAlignment );
                var oldReview = JsonSerializer.Deserialize( "{\"RibbonTab\": 4}", WorkspaceJson )!;
                Check( WorkspaceState.Restore( oldReview, null, null, false ).RibbonTab == StudioRibbonTab.Compare );
                Check( WorkspaceLayouts.Normalize( new()
                {
                    RibbonTab = oldReview.RibbonTab
                }, WorkspaceLayoutKind.Compare ).RibbonTab == StudioRibbonTab.Compare );

                Check( DocumentViewState.NormalizeZoom( double.NaN ) == DocumentViewState.DefaultZoom && DocumentViewState.NormalizeZoom( 9 ) == DocumentViewState.MaximumZoom && PdfViewState.NormalizeZoom( 9 ) == PdfViewState.MaximumZoom );
                Check( DocumentViewState.NormalizeFontSize( 1 ) == DocumentViewState.MinimumFontSize && DocumentViewState.NormalizeFontSize( double.PositiveInfinity ) == DocumentViewState.DefaultFontSize );
                Check( DocumentViewState.NormalizeIndentation( 99 ) == DocumentViewState.MaximumIndentation && DocumentViewState.NormalizeIndentation( 0 ) == DocumentViewState.MinimumIndentation );
                Check( PdfReferenceRegion.Default( new string( 'a', 64 ), 3 ).IsValid( 3 ) && !PdfReferenceRegion.Default( new string( 'a', 64 ), 4 ).IsValid( 3 ) );

                Check( Rejection( () => LanguageTag.Normalize( new string( 'a', 256 ) ) ).Contains( "255", StringComparison.Ordinal ) );
                Check( Rejection( () => BookStyles.Validate( BookStyles.Defaults[ 0 ] with
                {
                    Name = new string( 'n', 101 )
                } ) ).Contains( "100", StringComparison.Ordinal ) );
                await Task.CompletedTask;
                return;

                string Rejection( Action action )
                {
                    try
                    {
                        action();
                    }
                    catch ( InvalidDataException error )
                    {
                        return error.Message;
                    }

                    return "";
                }
            } );
        await Test( "Analysis snapshots stay immutable and superseded results cannot publish",
            async () =>
            {
                using var entered = new ManualResetEventSlim();
                using var release = new ManualResetEventSlim();
                var firstSource = "";
                var calls = 0;
                var project = new ReviewProject
                {
                    After = await Sample( "revision.epub" )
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
        // Introduced by d76ec3f5 "Freeze resource snapshots and split text projection into focused phases" (no issue
        // cited): resources expose immutable content, and revisions track every observable change across all read paths.
        // Issue #501 (TD-54): the step that wrote to an array from ToArray and never read it is removed; ToArray always
        // returns a new array, so that write could not reach the resource.
        await Test( "Resources expose immutable content and revisions track observable changes across every read path",
            () =>
            {
                var resources = new ResourceMap();
                byte[] input = [ 1, 2, 3 ];
                resources.Add( "asset.bin", [ .. input ] );
                var original = resources[ "asset.bin" ];
                var snapshot = resources.Snapshot();
                input[ 0 ] = 99;
                Check( original.SequenceEqual( new byte[] { 1, 2, 3 } ) && resources.Revision == 1 );
                var reads = new[]
                {
                    original, resources.Values.Single(), resources.Single().Value
                };
                Check( resources.TryGetValue( "asset.bin", out var found ) && found == original );
                foreach ( var read in reads )
                {
                    try
                    {
                        ( ( IList<byte> ) read )[ 0 ] = 8;
                        throw new CheckFailedException( "Resource storage was writable through a collection interface." );
                    }
                    catch ( NotSupportedException )
                    {
                    }
                }
                resources[ "asset.bin" ] = [ 1, 2, 3 ];
                Check( resources.Revision == 1 && resources[ "asset.bin" ] == original && ReferenceEquals( snapshot, resources.Snapshot() ) );
                resources[ "asset.bin" ] = original.SetItem( 1, 7 );
                Check( resources.Revision == 2 && original[ 1 ] == 2 && snapshot[ "asset.bin" ][ 1 ] == 2 && resources[ "asset.bin" ][ 1 ] == 7 );
                try
                {
                    resources[ "asset.bin" ] = default;
                    throw new CheckFailedException( "Uninitialized immutable content was accepted." );
                }
                catch ( ArgumentException )
                {
                }
                Check( resources.Revision == 2 && !resources.Remove( "missing" ) );
                resources.Clear();
                resources.Clear();
                Check( resources is { Revision: 3, Count: 0 } );
                return Task.CompletedTask;
            } );
        await Test( "Immutable resource versions freeze navigation inputs and invalidate comparison only on replacement",
            async () =>
            {
                var project = new ReviewProject
                {
                    Before = await Sample( "original.html" ),
                    After = await Sample( "revision.epub" )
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
        await Test( "Committed snapshots share unchanged assets and retain independent bytes after caller mutation",
            async () =>
            {
                var book = await Sample( "revision.epub" );
                var asset = new byte[ 1024 * 1024 ];
                new Random( 47 ).NextBytes( asset );
                book.Resources[ "large.bin" ] = [ .. asset ];
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                for ( var round = 0; round < 3; round ++ )
                {
                    session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", $"<p>asset{round}</p></body>" ) );
                    await session.ApplyDraftsAsync();
                }
                var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
                style.Properties[ "color" ] = "#334455";
                await session.ModifyStyleAsync( style );
                Check( session.HistoryCount == 4 && session.HistoryBytes < 2L * asset.Length );
                asset[ 0 ] ^= 255;
                await session.UndoAsync();
                await session.UndoAsync();
                Check( session.Project.After!.Resources[ "large.bin" ][ 0 ] != asset[ 0 ] && !buffer.Draft.Contains( "asset2" ) );
            } );
        await Test( "Review analysis caches content work across view changes and invalidates tracked resources documents and profiles",
            async () =>
            {
                var project = new ReviewProject
                {
                    Before = await Sample( "original.html" ),
                    After = await Sample( "revision.epub" )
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
        await Test( "Committed history enforces shared entry and byte budgets while retaining the nearest snapshot",
            async () =>
            {
                var session = new EditingSession( historyLimit: 2 );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                for ( var round = 0; round < 3; round ++ )
                {
                    session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", $"<p>round{round}</p></body>" ) );
                    await session.ApplyDraftsAsync();
                }
                Check( session is { HistoryCount: 2, TrimmedHistoryCount: 1, HistoryBytes: > 0 } );
                await session.UndoAsync();
                await session.UndoAsync();
                Check( session is { CanUndo: false, CanRedo: true } && buffer.Draft.Contains( "round0" ) && !buffer.Draft.Contains( "round1" ) );
                await session.RedoAsync();
                Check( buffer.Draft.Contains( "round1" ) && !buffer.Draft.Contains( "round2" ) && session.HistoryCount == 2 );
                var bounded = new EditingSession( historyByteLimit: 1 );
                bounded.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var draft = bounded.Open( BookSide.Revision, "book.xhtml" );
                for ( var round = 0; round < 3; round ++ )
                {
                    bounded.UpdateDraft( draft, draft.Draft.Replace( "</body>", $"<p>budget{round}</p></body>" ) );
                    await bounded.ApplyDraftsAsync();
                }
                Check( bounded is { HistoryCount: 1, TrimmedHistoryCount: 2 } );
                await bounded.UndoAsync();
                Check( bounded is { CanUndo: false, CanRedo: true } && !draft.Draft.Contains( "budget2" ) );
                var growing = new EditingSession( historyByteLimit: 50_000 );
                growing.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var current = growing.Open( BookSide.Revision, "book.xhtml" );
                for ( var round = 0; round < 2; round ++ )
                {
                    growing.UpdateDraft( current, current.Draft.Replace( "</body>", $"<p>growth{round}</p></body>" ) );
                    await growing.ApplyDraftsAsync();
                }
                Check( growing.HistoryCount == 2 );
                growing.Project.After!.Resources[ "oversize.bin" ] = [ .. new byte[ 100_000 ] ];
                await growing.UndoAsync();
                Check( growing is { CanRedo: true, CanUndo: false, HistoryCount: 1, HistoryBytes: > 50_000 }, "Oversize Undo must preserve its immediate Redo instead of a more distant Undo." );
                await growing.RedoAsync();
                Check( current.Draft.Contains( "growth1" ) && growing.Project.After!.Resources[ "oversize.bin" ].Length == 100_000 );
                var invalid = false;
                try
                {
                    _ = new EditingSession( historyByteLimit: 0 );
                }
                catch ( ArgumentOutOfRangeException error )
                {
                    invalid = error.ParamName == "historyByteLimit";
                }
                Check( invalid );
            } );
        await Test( "Session tracks direct buffer discard and exposes a read-only buffer collection",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.MarkSaved();
                var original = buffer.Draft;
                buffer.Update( original + "<!-- direct -->" );
                Check( session is { Dirty: true, HasDrafts: true } );
                var version = session.ChangeVersion;
                buffer.Discard();
                Check( session.ChangeVersion == version + 1 && !session.HasDrafts && buffer.Draft == original );
                Check( session.Buffers is ICollection<SourceBuffer> { IsReadOnly: true } );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                var detachedVersion = session.ChangeVersion;
                buffer.Update( original + "<!-- detached -->" );
                Check( session.ChangeVersion == detachedVersion && !session.HasDrafts );
            } );
        await Test( "Docking state normalizes clones and preserves logical groups hidden floating pins and selected identities",
            () =>
            {
                var state = WorkspaceDockingState.Normalize( null );
                state.Panes[ "find" ] = new()
                {
                    Region = ToolDockRegion.Right,
                    Order = 999,
                    Floating = true,
                    Pinned = true,
                    Bounds = new()
                    {
                        HasPosition = true,
                        X = double.NaN,
                        Y = - 99999999,
                        Width = double.PositiveInfinity,
                        Height = - 1,
                        Scale = 99
                    }
                };
                state.Panes[ "future-tool" ] = new();
                state.Selected[ ToolDockRegion.Right ] = "find";
                state.Selected[ ToolDockRegion.Left ] = "book";
                var restored = WorkspaceDockingState.Normalize( state );
                Check( WorkspaceDockingState.AdditionalPanes.All( pane => restored.Panes[ pane.Id ].Hidden ) && restored.Panes.Count == WorkspaceDockingState.Defaults.Length && restored.Panes[ "find" ].Region == ToolDockRegion.Right && restored.Panes[ "find" ].Order == 100 && restored.Panes[ "find" ].Floating && restored.Panes[ "find" ].Pinned && restored.Panes[ "find" ].Bounds is { X: 0, Width: 850, Height: 250, Scale: 8 } && !restored.Selected.ContainsKey( ToolDockRegion.Right ) && restored.Selected[ ToolDockRegion.Left ] == "book" );
                restored.Panes[ "find" ].Bounds.X = 40;
                Check( double.IsNaN( state.Panes[ "find" ].Bounds.X ) );
                Check( WorkspaceDockingState.Normalize( new()
                {
                    Version = 999
                } ).Panes[ "find" ].Region == ToolDockRegion.Bottom );
                return Task.CompletedTask;
            } );
        await Test( "Floating tool bounds remain reachable after monitor removal negative origins and DPI changes without mutating saved coordinates",
            () =>
            {
                var saved = new FloatingToolBounds
                {
                    HasPosition = true,
                    X = 6000,
                    Y = - 4000,
                    Width = 1800,
                    Height = 1400,
                    Scale = 1
                };
                var fitted = WorkspaceDockingState.KeepReachable( saved, [ new( 0, 40, 1600, 860, 2 ) ] );
                Check( fitted is { X: 0, Y: 40, Width: 800, Height: 430, Scale: 2 } && saved is { X: 6000, Width: 1800 } );
                var left = WorkspaceDockingState.KeepReachable( new()
                {
                    HasPosition = true,
                    X = - 1200,
                    Y = 20,
                    Width = 600,
                    Height = 400
                },
                    [ new( 0, 0, 1920, 1080 ), new( - 1280, 0, 1280, 1024 ) ] );
                Check( left is { X: - 1200, Y: 20 } );
                var fallback = WorkspaceDockingState.KeepReachable( new()
                {
                    X = double.NaN,
                    Y = double.PositiveInfinity
                }, [] );
                Check( double.IsFinite( fallback.X ) && double.IsFinite( fallback.Y ) && fallback is { Width: <= 1920, Height: <= 1080 } );
                return Task.CompletedTask;
            } );
        // Introduced by a75a91bf "Persist dock layouts and keep floating tools reachable across displays" (no issue cited):
        // a future docking version restores safe tool defaults and requires a compatibility copy, so the original project
        // bytes stay unchanged. Issue #512 (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson
        // fixture.
        await Test( "Future docking versions retain protected original project bytes and restore safe tool defaults",
            async () =>
            {
                var project = new ReviewProject
                {
                    Workspace =
                    {
                        Docking = WorkspaceDockingState.Normalize( null )
                    }
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path );
                    var bytes = await RewriteProjectJson( path, node => node[ "Workspace" ]![ "Docking" ]![ "Version" ] = 999 );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.RequiresCompatibilityCopy && loaded.LoadWarnings.Any( warning => warning.Contains( "docking" ) ) && loaded.Workspace.Docking!.Version == WorkspaceDockingState.CurrentVersion );
                    var rejected = false;
                    try
                    {
                        await loaded.SaveAsync( path );
                    }
                    catch ( InvalidOperationException )
                    {
                        rejected = true;
                    }
                    Check( rejected && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( bytes ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // Issue #502 (TD-55): saved docking and layout members are init-only, set by initializers and the project reader;
        // this protects saved panes, tool selections and a layout preset that reopen with their values, and a null pane
        // map that reopens with default docking and the invalid workspace warning while the project file stays unchanged.
        await Test( "Saved docking panes tool selections and layout presets reopen through init-only members and a null pane map is reported",
            async () =>
            {
                var docking = WorkspaceDockingState.Normalize( null );
                docking.Panes[ WorkspaceDockingState.FindPane ] = new()
                {
                    Region = ToolDockRegion.Left,
                    Order = 3,
                    Pinned = true,
                    Bounds = new()
                    {
                        HasPosition = true,
                        X = 120,
                        Width = 600,
                        Height = 400,
                        Scale = 1.5
                    }
                };
                docking.Selected[ ToolDockRegion.Left ] = WorkspaceDockingState.FindPane;
                var state = new WorkspaceState
                {
                    Docking = docking,
                    LayoutPresets =
                    {
                        [ WorkspaceLayoutKind.Edit ] = new()
                        {
                            InspectorPinned = true,
                            RibbonCollapsed = true,
                            RibbonTab = StudioRibbonTab.Styles,
                            ThreeWayWeights = [ .5, .25, .25 ],
                            Docking = docking,
                            Tools = new()
                            {
                                BottomVisible = false,
                                NavigatorTab = NavigatorTool.Book,
                                InspectorTab = InspectorTab.Css
                            },
                            Sources =
                            {
                                [ BookSide.Revision ] = new()
                                {
                                    Stacked = true,
                                    SplitRatio = .7
                                }
                            }
                        }
                    }
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await new ReviewProject
                    {
                        Workspace = state
                    }.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.LoadWarnings.Count == 0 && loaded.Workspace.Docking is { } reopened
                                                          && reopened.Panes[ WorkspaceDockingState.FindPane ] is { Region: ToolDockRegion.Left, Order: 3, Hidden: false, Pinned: true, Bounds: { HasPosition: true, X: 120, Width: 600, Height: 400, Scale: 1.5 } }
                                                          && reopened.Selected[ ToolDockRegion.Left ] == WorkspaceDockingState.FindPane,
                        "The saved docking did not reopen" );
                    var preset = loaded.Workspace.LayoutPresets[ WorkspaceLayoutKind.Edit ];
                    Check( preset is { InspectorPinned: true, RibbonCollapsed: true, RibbonTab: StudioRibbonTab.Styles, Tools: { BottomVisible: false, NavigatorTab: NavigatorTool.Book, InspectorTab: InspectorTab.Css } }
                           && preset.ThreeWayWeights.SequenceEqual( [ .5, .25, .25 ] ) && preset.Sources[ BookSide.Revision ] is { Stacked: true, SplitRatio: .7 }
                           && preset.Docking?.Panes[ WorkspaceDockingState.FindPane ].Pinned == true,
                        "The saved layout preset did not reopen" );

                    var damaged = await ReopenWithInvalidWorkspace( path, workspace => workspace[ "Docking" ]![ "Panes" ] = null );
                    Check( damaged.Workspace.Docking is null, "A null pane map was restored instead of reported" );
                }
                finally
                {
                    File.Delete( path );
                }
            } );

        await Test( "Explicit empty document lists preserve closed views while retaining resources and inactive editor context",
            async () =>
            {
                var book = await Html( "<p>Retained book.</p>", name: "closed.html" );
                var state = new WorkspaceState
                {
                    Mode = WorkMode.Compare,
                    ActiveSide = BookSide.Original,
                    ActivePath = null,
                    OpenDocuments =
                    {
                        [ BookSide.Original ] = []
                    }
                };
                state.ViewFor( BookSide.Original, "closed.html" ).SelectionStart = 4;
                state.ViewFor( BookSide.Original, "closed.html" ).SelectionEnd = 10;
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await new ReviewProject
                    {
                        Before = book,
                        Workspace = state
                    }.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.Workspace.ActivePath is null && loaded.Workspace.OpenDocuments[ BookSide.Original ].Count == 0 && loaded.Workspace.ResourceFor( BookSide.Original, loaded.Before! ) is null && loaded.Workspace.ViewFor( BookSide.Original, "closed.html" ).SelectionStart == 4 && loaded.Before!.GetDocumentSource( "closed.html" ) == book.GetDocumentSource( "closed.html" ) );
                    loaded.Workspace.ActivePath = "closed.html";
                    Check( loaded.Workspace.OpenDocumentPathsFor( BookSide.Original, loaded.Before! ).SequenceEqual( new[] { "closed.html" } ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );

        // Introduced by 51f56cb2 "Persist open document state and validate versioned project review data" (no issue cited):
        // a versioned manifest keeps the review, proof calibration, profile and independent editor locations together.
        await Test( "Versioned project manifests retain review proof calibration profile and independent editor locations together",
            async () =>
            {
                var before = await Sample( "original.html" );
                var after = await Sample( "revision.epub" );
                var pdf = await File.ReadAllBytesAsync( Path.Combine( SamplesDirectory, "source.pdf" ) );
                var options = new CompareOptions( false, false, true, TextScope.All );
                var comparison = ComparisonEngine.Compare( before, after, options );
                var change = comparison.Changes.First();
                var marker = comparison.Before.Pages.First();
                var region = new PdfReferenceRegion( Convert.ToHexString( SHA256.HashData( pdf ) ), 2, .1, .2, .3, .4 );
                var proof = new PdfVerification( change.Fingerprint,
                    region.SourceHash,
                    2,
                    change.BeforeStart,
                    change.BeforeLength,
                    change.AfterStart,
                    change.AfterLength,
                    "original.html",
                    "book.xhtml",
                    "versioned-calibration",
                    region,
                    DateTimeOffset.Parse( "2026-11-16T12:00:00Z", CultureInfo.InvariantCulture ),
                    TextScope.All );
                var defaults = new ValidationProfile();
                var project = new ReviewProject
                {
                    Before = before,
                    After = after,
                    PdfContent = [ .. pdf ],
                    PdfName = "versioned-scan.pdf",
                    PdfPage = 2,
                    Options = options,
                    Reviewed = [ change.Fingerprint ],
                    PdfRegions = [ region ],
                    PdfVerifications = [ proof ],
                    PageMapping = new()
                    {
                        Offset = 3,
                        Anchors = [ new( marker.Key, 2 ) ]
                    },
                    Profile = defaults with
                    {
                        AllowedClasses = ValidationProfile.Set( defaults.AllowedClasses.Append( "editorial-note" ) ),
                        AllowedCssProperties = ValidationProfile.Set( defaults.AllowedCssProperties.Where( name => name != "letter-spacing" ) ),
                        AllowInlineStyles = true
                    }
                };
                var state = project.Workspace;
                state.Mode = WorkMode.Compare;
                state.ThreeWay = true;
                state.ActiveSide = BookSide.Revision;
                state.ActivePath = "book.xhtml";
                state.Editor = EditorView.Split;
                state.ViewFor( BookSide.Original, "original.html" ).Editor = EditorView.Code;
                var view = state.ViewFor( BookSide.Revision, "book.xhtml" );
                view.Editor = EditorView.Split;
                view.ActiveSubview = EditorView.Code;
                view.Selection = new( new( BookSide.Revision, "book.xhtml" )
                {
                    SourceOffset = 20
                }, new( BookSide.Revision, "book.xhtml" )
                {
                    SourceOffset = 8
                } );
                view.CodeReading = new( new( BookSide.Revision, "book.xhtml" )
                {
                    SourceOffset = 8
                }, .25 );
                view.DesignReading = new( new( BookSide.Revision, "book.xhtml", "page1" ), .5 );
                state.ViewFor( BookSide.Revision, "nav.xhtml" ).Editor = EditorView.Code;
                state.OpenDocuments[ BookSide.Revision ] = [ "nav.xhtml", "book.xhtml", "nav.xhtml", "missing.xhtml" ];
                state.PdfView = new()
                {
                    Page = 2,
                    Zoom = 1.3,
                    FitWidth = false,
                    ViewportX = .2,
                    ViewportY = .4
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path );
                    await using ( var zip = await ZipFile.OpenReadAsync( path ) )
                    {
                        using ( var json = await JsonDocument.ParseAsync( await zip.GetEntry( "project.json" )!.OpenAsync() ) )
                        {
                            Check( json.RootElement.GetProperty( "Version" ).GetInt32() == ReviewProject.CurrentVersion && json.RootElement.GetProperty( "Workspace" ).GetProperty( "Version" ).GetInt32() == WorkspaceState.CurrentVersion );
                        }
                    }

                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded is { RequiresCompatibilityCopy: false, LoadWarnings.Count: 0 } && loaded.Reviewed.SetEquals( project.Reviewed ) && loaded.PdfVerifications.Single() == proof && loaded.PdfRegions.Single() == region && loaded.PageMapping.Offset == 3 && loaded.PageMapping.Anchors.SequenceEqual( project.PageMapping.Anchors ) && loaded.Profile.AllowedClasses.SetEquals( project.Profile.AllowedClasses ) && loaded.Profile.AllowedCssProperties.SetEquals( project.Profile.AllowedCssProperties ) && loaded.Profile.AllowInlineStyles && loaded.Options == options );
                    var restored = loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
                    Check( restored is { Editor: EditorView.Split, ActiveSubview: EditorView.Code } && restored.Selection!.Anchor.SourceOffset == 20 && restored.Selection.Active.SourceOffset == 8 && restored.CodeReading?.Fraction == .25 && restored.DesignReading?.Fraction == .5 && loaded.Workspace.Documents.ContainsKey( "Revision:nav.xhtml" ) && loaded.Workspace.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "nav.xhtml", "book.xhtml" } ) && loaded.Workspace.PdfView is { ViewportY: .4, Zoom: 1.3 } );
                    Check( loaded.PdfContent.SequenceEqual( pdf ) && before.Resources.All( r => loaded.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && after.Resources.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && ComparisonEngine.Compare( loaded.Before!, loaded.After!, loaded.Options ).Changes.Select( item => item.Fingerprint ).SequenceEqual( comparison.Changes.Select( item => item.Fingerprint ) ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // Introduced by 51f56cb2 "Persist open document state and validate versioned project review data" (no issue cited):
        // invalid profile collections, calibration entries and comparison scope are rejected before any file changes.
        // Issue #512 (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson fixture.
        await Test( "Versioned review state rejects invalid profile collections calibration entries and comparison scope before changing files",
            async () =>
            {
                foreach ( var field in new[]
                         {
                             "AllowedElements",
                             "AllowedAttributes",
                             "AllowedClasses",
                             "AllowedCssProperties",
                             "AllowedMetadata",
                             "AllowedMetadataProperties",
                             "null-anchor",
                             "unknown-scope"
                         } )
                {
                    var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                    try
                    {
                        await new ReviewProject().SaveAsync( path );
                        var bytes = await RewriteProjectJson( path,
                            json =>
                            {
                                switch ( field )
                                {
                                    case "null-anchor":
                                        json[ "Mapping" ]![ "Anchors" ] = new JsonArray( ( JsonNode? ) null );
                                        break;
                                    case "unknown-scope":
                                        json[ "Options" ]![ "Scope" ] = 999;
                                        break;
                                    default:
                                        json[ "Profile" ]![ field ] = null;
                                        break;
                                }
                            } );
                        var rejected = false;
                        try
                        {
                            await ReviewProject.LoadAsync( path );
                        }
                        catch ( InvalidDataException ex )
                        {
                            rejected = ex.Message.Contains( field switch
                            {
                                "null-anchor" => "calibration anchor",
                                "unknown-scope" => "comparison scope",
                                _ => field
                            } ) && ex.Message.Contains( "not been opened or changed" );
                        }
                        Check( rejected && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( bytes ), field );
                    }
                    finally
                    {
                        File.Delete( path );
                    }
                }
            } );

        await Test( "Workspace layout slots normalize and isolate sizes tabs source renderers and defaults without touching document state",
            async () =>
            {
                var state = new WorkspaceState
                {
                    Mode = WorkMode.Compare,
                    Flow = DocumentFlow.Continuous,
                    Scope = BookViewScope.EntireEpub
                };
                var preset = WorkspaceLayouts.Default( WorkspaceLayoutKind.Compare );
                preset.NavigatorPinned = true;
                preset.Tools.NavigatorWidth = 999;
                preset.Tools.InspectorWidth = double.NaN;
                preset.Tools.BottomHeight = - 5;
                preset.Tools.ToolTab = ( BottomTool ) 99;
                preset.TwoWayWeights = [ 1, 3 ];
                preset.Sources[ BookSide.Revision ] = new()
                {
                    Editor = EditorView.Split,
                    Stacked = true,
                    SplitRatio = 99
                };
                state.LayoutPresets[ WorkspaceLayoutKind.Compare ] = preset;
                var normal = WorkspaceLayouts.NormalizePresets( state.LayoutPresets );
                var copy = normal[ WorkspaceLayoutKind.Compare ];
                Check( copy.Tools is { NavigatorWidth: 520, InspectorWidth: 250, BottomHeight: 90, ToolTab: BottomTool.PdfAlignment } && copy.TwoWayWeights.SequenceEqual( new[] { .25, .75 } ) && copy.Sources[ BookSide.Revision ].SplitRatio == .85 );
                copy.Tools.NavigatorWidth = 200;
                copy.Sources[ BookSide.Revision ].Editor = EditorView.Code;
                Check( preset.Tools.NavigatorWidth == 999 && preset.Sources[ BookSide.Revision ].Editor == EditorView.Split );
                Check( !WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit ).Tools.BottomVisible && WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit ).Tools.NavigatorTab == NavigatorTool.Book && WorkspaceLayouts.Default( WorkspaceLayoutKind.PdfCompare ).InspectorHidden && WorkspaceLayouts.Current( state ) == WorkspaceLayoutKind.Compare );
                state.ThreeWay = true;
                Check( WorkspaceLayouts.Current( state ) == WorkspaceLayoutKind.PdfCompare );
                state.Mode = WorkMode.Edit;
                Check( WorkspaceLayouts.Current( state ) == WorkspaceLayoutKind.Edit );
                var book = await Sample( "revision.epub" );
                var original = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                state.ToolLayout = new()
                {
                    NavigatorWidth = 310,
                    InspectorWidth = 280,
                    BottomHeight = 230,
                    NavigatorTab = NavigatorTool.Book,
                    InspectorTab = InspectorTab.Css,
                    ToolTab = BottomTool.Find
                };
                state.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom = 1.7;
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                // Serialize normalized values: nonfinite view inputs are never written into a project.
                state.LayoutPresets = WorkspaceLayouts.NormalizePresets( state.LayoutPresets );
                try
                {
                    await new ReviewProject
                    {
                        After = book,
                        Workspace = state
                    }.SaveAsync( path );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( !loaded.RequiresCompatibilityCopy && loaded.Workspace.ToolLayout!.NavigatorWidth == 310 && loaded.Workspace.ToolLayout.ToolTab == BottomTool.Find && loaded.Workspace.LayoutPresets[ WorkspaceLayoutKind.Compare ].Sources[ BookSide.Revision ].Stacked && loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.7 && original.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // Introduced by 921241d4 "Add project-scoped Edit Compare and PDF workspace layouts" (no issue cited): a future
        // saved layout version recovers safe defaults, and saving over the unmodified original project is refused.
        // Issue #512 (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson fixture.
        await Test( "Future saved layout versions recover safely and protect the unmodified original project",
            async () =>
            {
                var project = new ReviewProject
                {
                    After = await Sample( "revision.epub" )
                };
                project.Workspace.LayoutPresets[ WorkspaceLayoutKind.Edit ] = WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path );
                    var original = await RewriteProjectJson( path, json => json[ "Workspace" ]![ "LayoutPresets" ]![ "Edit" ]![ "Version" ] = 999 );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.RequiresCompatibilityCopy && loaded.LoadWarnings.Any( message => message.Contains( "saved workspace layout" ) ) && !loaded.Workspace.LayoutPresets[ WorkspaceLayoutKind.Edit ].Tools.BottomVisible );
                    var rejected = false;
                    try
                    {
                        await loaded.SaveAsync( path );
                    }
                    catch ( InvalidOperationException )
                    {
                        rejected = true;
                    }
                    Check( rejected && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( original ) );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        await Test( "Language tags normalize BCP 47 scripts regions extensions and grandfathered forms without changing culture",
            () =>
            {
                var culture = CultureInfo.CurrentCulture;
                var ui = CultureInfo.CurrentUICulture;
                foreach ( var ( input, expected ) in new[]
                         {
                             ( "SR-latn-rs", "sr-Latn-RS" ),
                             ( "sr-CYRL", "sr-Cyrl" ),
                             ( "zh-hant-tw", "zh-Hant-TW" ),
                             ( "es-419", "es-419" ),
                             ( "sl-rozaj-biske-1994", "sl-rozaj-biske-1994" ),
                             ( "EN-us-U-CA-gregory-X-PROOF", "en-US-u-ca-gregory-x-proof" ),
                             ( "x-Editor", "x-editor" ),
                             ( "I-KLINGON", "i-klingon" ),
                             ( "SGN-be-fr", "sgn-BE-FR" ),
                             ( "de-CH-1901", "de-CH-1901" ),
                             ( "ZH-yue-hk", "zh-yue-HK" ),
                             ( "ABCD-latn", "abcd-Latn" ),
                             ( "sr-X-A-b", "sr-x-a-b" )
                         } )
                {
                    Check( LanguageTag.Normalize( input ) == expected, input );
                }

                foreach ( var input in new[]
                         {
                             "",
                             "sr_RS",
                             "sr--Latn",
                             "en-",
                             " sr-Latn",
                             "sr-Latn ",
                             "en-ＵＳ",
                             "e",
                             "x",
                             "en-u",
                             "en-u-ca-u-nu",
                             "sl-rozaj-ROZAJ",
                             "en-x",
                             "x-editorial",
                             "en-x-editorial",
                             "en-a-1",
                             "en-US-a-foo-a-bar",
                             "zh-yue-yue-yue-yue",
                             "en-Latn-Latn",
                             "1en",
                             new string( 'a', 256 )
                         } )
                {
                    var rejected = false;
                    try
                    {
                        LanguageTag.Normalize( input );
                    }
                    catch ( InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected, input );
                }
                Check( ReferenceEquals( culture, CultureInfo.CurrentCulture ) && ReferenceEquals( ui, CultureInfo.CurrentUICulture ) );
                return Task.CompletedTask;
            } );
        // Issue #176 (EDIT-14): element language changes only the element; this protects IDs, references, comments,
        // bytes and an exact Unicode selection while the inherited language is kept.
        await Test( "Element language patches preserve IDs references comments bytes and exact Unicode selection while retaining inherited language",
            () =>
            {
                const string source = "<h:html xmlns:h='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'>\r\n<h:head/><h:body><h:p id='p' class='body-text' lang = 'de' xml:lang=\"de\"><h:span id='s'>word 😀 &amp; text</h:span><h:a href='#s'>back</h:a></h:p><!-- <fake lang='pl'/> --></h:body></h:html>";
                const string emoji = "😀";
                var offset = source.IndexOf( emoji, StringComparison.Ordinal );
                var target = SourceLanguage.Describe( source, offset + emoji.Length, offset );
                Check( target is { Name: "h:span", Id: "s", Language: null, InheritedLanguage: "de", Document: false, Line: 2 } );
                var preview = SourceLanguage.Preview( source, target, new( LanguageMode.Tag, "SR-latn" ), new() );
                const string opening = "<h:span id='s' lang=\"sr-Latn\" xml:lang=\"sr-Latn\">";
                Check( preview.After == source.Replace( "<h:span id='s'>", opening ) && preview.Changes.Count == 1 && preview.After.Substring( preview.MapOffset( offset ), emoji.Length ) == emoji );
                var changed = SourceLanguage.Describe( preview.After, preview.MapOffset( offset ), preview.MapOffset( offset ) );
                Check( changed is { Language: "sr-Latn", XmlLanguage: "sr-Latn", InheritedLanguage: "de" } );
                var inherited = SourceLanguage.Preview( preview.After, changed, new( LanguageMode.Inherit ), new() );
                var inheritedTarget = SourceLanguage.Describe( inherited.After, inherited.MapOffset( preview.MapOffset( offset ) ), inherited.MapOffset( preview.MapOffset( offset ) ) );
                Check( inheritedTarget.Language is null && inheritedTarget.XmlLanguage is null && inheritedTarget.InheritedLanguage == "de" && inherited.After.Contains( "id='s'" ) && inherited.After.Contains( "<!-- <fake lang='pl'/> -->" ) );
                using var json = JsonDocument.Parse( JsonSerializer.Serialize( target, FixtureJson.Default.SourceLanguageTarget ) );
                Check( !json.RootElement.TryGetProperty( "Source", out _ ) );
                return Task.CompletedTask;
            } );
        // Issue #176 (EDIT-14): document language changes only its scope; this protects child overrides, the active
        // profile and the stale-source guards for unknown and inherited languages.
        await Test( "Document unknown and inherit language scopes preserve child overrides and active profile and stale-source guards",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'><head/><body><p id='p' lang='de' xml:lang='de'>text</p><img id='image' src='image.png' alt='Image'/></body></html>";
                var root = SourceLanguage.Describe( source, 0, 0, true );
                var preview = SourceLanguage.Preview( source, root, new( LanguageMode.Tag, "sr-cYRL" ), new() );
                var xml = XDocument.Parse( preview.After );
                XNamespace ns = "http://www.w3.org/1999/xhtml";
                Check( root.Document && xml.Root!.Attribute( "lang" )!.Value == "sr-Cyrl" && xml.Root.Attribute( XNamespace.Xml + "lang" )!.Value == "sr-Cyrl" && xml.Descendants( ns + "p" ).Single().Attribute( "lang" )!.Value == "de" );
                var image = SourceLanguage.Describe( source, source.IndexOf( "<img", StringComparison.Ordinal ), source.IndexOf( "<img", StringComparison.Ordinal ) );
                var unknown = SourceLanguage.Preview( source, image, new( LanguageMode.Unknown ), new() );
                Check( unknown.After.Contains( "alt='Image' lang=\"\" xml:lang=\"\"/>" ) && XDocument.Parse( unknown.After ).Descendants( ns + "img" ).Single().Attribute( "lang" )!.Value == "" );
                var paragraph = SourceLanguage.Describe( source, source.IndexOf( "text", StringComparison.Ordinal ), source.IndexOf( "text", StringComparison.Ordinal ) );
                var baseline = new ValidationProfile();
                var profile = baseline with
                {
                    AllowedAttributes = ValidationProfile.Set( baseline.AllowedAttributes.Where( name => name != "xml:lang" ) )
                };
                var rejected = false;
                try
                {
                    SourceLanguage.Preview( source, paragraph, new( LanguageMode.Tag, "sr-Latn" ), profile );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected );
                var inherited = SourceLanguage.Preview( source, paragraph, new( LanguageMode.Inherit ), profile );
                Check( XDocument.Parse( inherited.After ).Descendants( ns + "p" ).Single().Attributes().All( attribute => attribute.Name.LocalName != "lang" ) );
                rejected = false;
                try
                {
                    SourceLanguage.Preview( source + "<!-- newer -->", paragraph, new( LanguageMode.Tag, "en" ), new() );
                }
                catch ( InvalidOperationException )
                {
                    rejected = true;
                }
                Check( rejected );
                var unchanged = SourceLanguage.Preview( source, root, new( LanguageMode.Tag, "en" ), new() );
                Check( unchanged.Changes.Count == 0 && unchanged.After == source );
                Canceled( () => SourceLanguage.Describe( source, 0, 0, ct: new CancellationToken( true ) ) );
                return Task.CompletedTask;
            } );
        // Issue #173 (CODE-02): the source editor folds and matches tags; this protects multiline XML folds and paired
        // names through quotes, namespaces, comments and CRLF.
        await Test( "Source layout maps multiline XML folds and exact paired names through quotes namespaces comments and CRLF",
            () =>
            {
                const string text = "<r xmlns:q='urn:q'>\r\n<q:p a='>'>\n<!-- <fake/> -->text<![CDATA[<fake>]]></q:p>\r<x/>\n</r>";
                var result = SourceLayout.Analyze( text );
                Check( result.Folds.Count == 2 && result.Pairs.Count == 2 && !result.Truncated );
                var start = text.IndexOf( "<q:p", StringComparison.Ordinal ) + 1;
                var close = text.IndexOf( "</q:p>", StringComparison.Ordinal ) + 2;
                Check( result.MatchAt( start ) == new SourceSpan( close, 3 ) && result.MatchAt( close ) == new SourceSpan( start, 3 ) );
                Check( result.PairAt( text.IndexOf( "fake", StringComparison.Ordinal ) ) is null );
                var namespacedFold = result.Folds.Single( fold => fold.Label == "q:p" );
                Check( text.Substring( namespacedFold.Offset, namespacedFold.Length ) == "\n<!-- <fake/> -->text<![CDATA[<fake>]]>" && result.Folds.All( fold => fold.Offset >= 0 && fold.Offset + fold.Length <= text.Length ) );
                var rejected = false;
                try
                {
                    SourceLayout.Analyze( "<r>\n<p></r>" );
                }
                catch ( XmlException )
                {
                    rejected = true;
                }
                Check( rejected );
                return Task.CompletedTask;
            } );
        // Issue #173 (CODE-02): the source editor matches brackets; this protects CSS delimiters that ignore escaped
        // text, comments, strings and URL payloads and never pair mismatched brackets.
        await Test( "Source layout CSS delimiters exclude escaped text comments strings and URL payloads and avoid mismatched pairs",
            () =>
            {
                const string css = "/* { ignored } */\n.x {\n content:'{} [()]';\n color:rgb(1,2,3);\n &[data='('] { x:y; }\n background:url(images/a{b}[c].png);\n escaped\\{name:1;\n}";
                var result = SourceLayout.Analyze( css, true );
                Check( result.Pairs.Count == 5 && result.Folds.Count == 1, "CSS pairs: " + result.Pairs.Count );
                var start = css.IndexOf( ".x {", StringComparison.Ordinal ) + 3;
                Check( result.MatchAt( start ) == new SourceSpan( css.LastIndexOf( '}' ), 1 ) );
                Check( result.PairAt( css.IndexOf( "{b}", StringComparison.Ordinal ) ) is null );
                Check( result.PairAt( css.IndexOf( "{}", StringComparison.Ordinal ) ) is null );
                Check( SourceLayout.Analyze( ".x{[)}", true ).Pairs.Count == 0 );
                Check( SourceLayout.Analyze( ".x{ content:'unclosed {}", true ).Pairs.Count == 0 );
                Check( SourceLayout.Analyze( ".x{ /* unclosed {}", true ).Pairs.Count == 0 );
                var url = css.IndexOf( "url(", StringComparison.Ordinal ) + 3;
                Check( result.MatchAt( url ) == new SourceSpan( css.IndexOf( ");", url, StringComparison.Ordinal ), 1 ) );
                return Task.CompletedTask;
            } );
        // Issue #173 (CODE-02): Code and Split keep resource-local folding, guide, indentation and word-wrap preferences;
        // this protects bounded fold storage, cancellation and the preferences restored from saved and older workspaces.
        await Test( "Source layout bounds region storage cancels work and restores resource-local editing preferences",
            async () =>
            {
                var large = "<r>" + string.Concat( Enumerable.Repeat( "<p>\ntext\n</p>", SourceLayout.MaximumRegions + 5 ) ) + "</r>";
                var result = SourceLayout.Analyze( large );
                Check( result is { Truncated: true, Folds.Count: SourceLayout.MaximumRegions, Pairs.Count: SourceLayout.MaximumRegions } );
                Canceled( () => SourceLayout.Analyze( large, ct: new CancellationToken( true ) ) );
                var book = await Sample( "revision.epub" );
                var state = new WorkspaceState();
                var view = state.ViewFor( BookSide.Revision, "book.xhtml" );
                view.SourceWordWrap = true;
                view.SourceIndentationSize = 999;
                view.SourceTabsToSpaces = false;
                view.SourceFolding = true;
                view.SourceIndentationGuides = true;
                view.SourceMatchBrackets = false;
                var restored = WorkspaceState.Restore( state, null, book, false ).ViewFor( BookSide.Revision, "book.xhtml" );
                Check( restored is { SourceWordWrap: true, SourceIndentationSize: 8, SourceTabsToSpaces: false, SourceFolding: true, SourceIndentationGuides: true, SourceMatchBrackets: false } );
                Check( view.SourceIndentationSize == 999 );
                var legacy = JsonSerializer.Deserialize( "{\"Version\":1,\"Documents\":{\"Revision:book.xhtml\":{}}}", WorkspaceJson )!;
                var defaults = WorkspaceState.Restore( legacy, null, book, false ).ViewFor( BookSide.Revision, "book.xhtml" );
                Check( defaults is { SourceWordWrap: false, SourceIndentationSize: 4, SourceTabsToSpaces: true, SourceFolding: false, SourceIndentationGuides: false, SourceMatchBrackets: true } );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await new ReviewProject
                    {
                        After = book,
                        Workspace = state
                    }.SaveAsync( path );
                    var project = await ReviewProject.LoadAsync( path );
                    var saved = project.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
                    Check( !project.RequiresCompatibilityCopy && saved is { SourceWordWrap: true, SourceIndentationSize: 8, SourceTabsToSpaces: false, SourceFolding: true, SourceIndentationGuides: true, SourceMatchBrackets: false } );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // Introduced by a8248cbe "Verify portable project payloads and moved Edit-only sessions" (no issue cited): a
        // project reopens moved HTML, EPUB, optional PDF and Edit-only sessions after all its input files are removed.
        await Test( "Portable projects reopen moved HTML EPUB optional PDF and Edit-only sessions after all input files are removed",
            async () =>
            {
                var directory = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString() );
                var inputs = Path.Combine( directory, "inputs" );
                var packages = Path.Combine( directory, "packages" );
                var moved = Path.Combine( directory, "moved" );
                Directory.CreateDirectory( Path.Combine( inputs, "assets" ) );
                Directory.CreateDirectory( packages );
                Directory.CreateDirectory( moved );
                try
                {
                    await File.WriteAllTextAsync( Path.Combine( inputs, "baseline.html" ), "<html><head><title>Portable baseline</title><link rel='stylesheet' href='assets/book.css'/></head><body><p class='hidden'>Hidden original</p><p id='text'>Portable čćж original</p><img src='assets/pixel.png' alt='Pixel'/></body></html>" );
                    await File.WriteAllTextAsync( Path.Combine( inputs, "assets/book.css" ), ".hidden { display:none; }" );
                    await File.WriteAllBytesAsync( Path.Combine( inputs, "assets/pixel.png" ), Convert.FromBase64String( "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=" ) );
                    File.Copy( Path.Combine( SamplesDirectory, "revision.epub" ), Path.Combine( inputs, "baseline.epub" ) );
                    File.Copy( Path.Combine( SamplesDirectory, "revision.epub" ), Path.Combine( inputs, "revision.epub" ) );
                    File.Copy( Path.Combine( SamplesDirectory, "source.pdf" ), Path.Combine( inputs, "scan.pdf" ) );
                    var html = await Book.LoadAsync( Path.Combine( inputs, "baseline.html" ) );
                    var epub = await Book.LoadAsync( Path.Combine( inputs, "baseline.epub" ) );
                    var revision = await Book.LoadAsync( Path.Combine( inputs, "revision.epub" ) );
                    var pdf = await File.ReadAllBytesAsync( Path.Combine( inputs, "scan.pdf" ) );
                    var cases = new[]
                    {
                        ( "html-compare", html, true, false ),
                        ( "html-pdf", html, true, true ),
                        ( "epub-compare", epub, true, false ),
                        ( "epub-pdf", epub, true, true ),
                        ( "edit-only", null, true, false ),
                        ( "edit-pdf", null, true, true ),
                        ( "original-only", html, false, false )
                    };
                    var expected = new Dictionary<string, ReviewProject>();
                    foreach ( var ( name, before, hasRevision, hasPdf ) in cases )
                    {
                        var project = new ReviewProject
                        {
                            Before = before,
                            After = hasRevision ? revision : null,
                            PdfContent = hasPdf ? [ .. pdf ] : default,
                            PdfName = hasPdf ? "scan.pdf" : null,
                            Workspace = new()
                            {
                                Mode = before is null ? WorkMode.Edit : WorkMode.Compare,
                                ActiveSide = hasRevision ? BookSide.Revision : BookSide.Original
                            },
                            Reviewed = [ "proof-state" ]
                        };
                        expected.Add( name, project );
                        await project.SaveAsync( Path.Combine( packages, name + ".bookproof" ) );
                    }
                    Directory.Delete( inputs, true );
                    foreach ( var ( name, project ) in expected )
                    {
                        var path = Path.Combine( moved, name + ".bookproof" );
                        File.Move( Path.Combine( packages, name + ".bookproof" ), path );
                        var loaded = await ReviewProject.LoadAsync( path );
                        Check( loaded is { RequiresCompatibilityCopy: false, LoadWarnings.Count: 0 } && loaded.Reviewed.Contains( "proof-state" ), name );
                        foreach ( var pair in new[]
                                 {
                                     ( project.Before, loaded.Before ),
                                     ( project.After, loaded.After )
                                 } )
                        {
                            Check( pair.Item1 is null == pair.Item2 is null, name );
                            if ( pair.Item1 is null )
                                continue;
                            Check( pair.Item2!.Name == pair.Item1.Name && pair.Item2.IsEpub == pair.Item1.IsEpub && pair.Item2.SourcePath is null && pair.Item1.Resources.Count == pair.Item2.Resources.Count && pair.Item1.Resources.All( r => pair.Item2.Resources[ r.Key ].SequenceEqual( r.Value ) ),
                                name + " resource bytes" );
                        }
                        Check( project.PdfContent.IsDefault ? loaded.PdfContent.IsDefault : loaded.PdfContent.SequenceEqual( pdf ) && loaded.PdfName == "scan.pdf", name + " PDF" );
                        if ( project.Before == html )
                        {
                            Check( !TextProjection.Build( loaded.Before!, new CompareOptions() ).Text.Contains( "Hidden original" ) && loaded.Before!.Resources.ContainsKey( "assets/pixel.png" ) );
                        }

                        if ( project.Before is null )
                        {
                            Check( loaded is { Workspace: { Mode: WorkMode.Edit, ActiveSide: BookSide.Revision }, Before: null } );
                        }

                        await using var zip = await ZipFile.OpenReadAsync( path );
                        Check( zip.GetEntry( "before.bin" ) is not null == project.Before is not null && zip.GetEntry( "after.bin" ) is not null == project.After is not null && zip.GetEntry( "source.pdf" ) is not null != project.PdfContent.IsDefault,
                            name + " payloads" );
                    }
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } );
        // Introduced by cb85e58d "Preserve project compatibility data and protect recovered inputs" (no issue cited):
        // unsupported, ambiguous and malformed manifests are rejected without changing the file. Issue #512 (TD-65): the
        // manifest is rewritten through the asynchronous RewriteProjectJson fixture.
        await Test( "Project compatibility rejects unsupported ambiguous and malformed manifests without changing files",
            async () =>
            {
                var project = new ReviewProject
                {
                    After = await Html( "<p>Book</p>" )
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    foreach ( var kind in new[]
                             {
                                 "future",
                                 "zero",
                                 "missing",
                                 "string",
                                 "null-state",
                                 "unknown-state",
                                 "null-citations",
                                 "missing-citation-schema",
                                 "future-citation-schema",
                                 "malformed",
                                 "duplicate-field",
                                 "duplicate-nested",
                                 "duplicate-entry",
                                 "unsafe-entry"
                             } )
                    {
                        await project.SaveAsync( path );
                        var original = await RewriteProjectJson( path,
                            node =>
                            {
                                switch ( kind )
                                {
                                    case "future":
                                        node[ "Version" ] = 999;
                                        break;
                                    case "zero":
                                        node[ "Version" ] = 0;
                                        break;
                                    case "missing":
                                        node.Remove( "Version" );
                                        break;
                                    case "string":
                                        node[ "Version" ] = "2";
                                        break;
                                    case "null-state":
                                        node[ "Profile" ] = null;
                                        break;
                                    case "unknown-state":
                                        node[ "Profile" ]![ "FutureRule" ] = true;
                                        break;
                                    case "null-citations":
                                        node[ "Citations" ] = null;
                                        break;
                                    case "missing-citation-schema":
                                        node[ "Citations" ]!.AsObject().Remove( "SchemaVersion" );
                                        break;
                                    case "future-citation-schema":
                                        node[ "Citations" ]![ "SchemaVersion" ] = CitationLibrary.CurrentVersion + 1;
                                        break;
                                }
                            },
                            json => kind switch
                            {
                                "malformed" => "{",
                                "duplicate-field" => json.Insert( 1, "\"version\":2," ),
                                "duplicate-nested" => json.Replace( "\"Profile\":{", "\"Profile\":{\"AllowInlineStyles\":false," ),
                                _ => json
                            },
                            zip => kind is "duplicate-entry" or "unsafe-entry" ? AddEntry( zip, kind == "duplicate-entry" ? "project.json" : "../outside.txt", [ 42 ] ) : Task.CompletedTask );
                        var rejected = false;
                        try
                        {
                            await ReviewProject.LoadAsync( path );
                        }
                        catch ( InvalidDataException ex )
                        {
                            rejected = true;
                            Check( ex.Message.Length > 30 && ( kind != "future" || ex.Message.Contains( "999" ) && ex.Message.Contains( "versions 1 and 2" ) ), ex.Message );
                        }
                        Check( rejected && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( original ), kind );
                    }
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // Introduced by cb85e58d "Preserve project compatibility data and protect recovered inputs" (no issue cited):
        // unknown top-level settings and attachments survive repeated saves. Issue #512 (TD-65): the manifest is rewritten
        // through the asynchronous RewriteProjectJson fixture.
        await Test( "Project compatibility retains unknown top-level settings and attachments through repeated saves",
            async () =>
            {
                var project = new ReviewProject
                {
                    After = await Html( "<p id='x'>Book</p>" ),
                    Reviewed = [ "reviewed" ],
                    PageMapping = new()
                    {
                        Offset = 4
                    }
                };
                var directory = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString() );
                Directory.CreateDirectory( directory );
                var path = Path.Combine( directory, "input.bookproof" );
                var copy = Path.Combine( directory, "copy.bookproof" );
                var attachment = new byte[] { 0, 1, 255, 17 };
                try
                {
                    await project.SaveAsync( path );
                    await RewriteProjectJson( path, node => node[ "FutureOptionalData" ] = JsonNode.Parse( "{\"nested\":[1,\"Unicode čćж\",null]}" ),
                        changeEntries: zip => AddEntry( zip, "extensions/future.bin", attachment ) );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded is { RequiresCompatibilityCopy: false, LoadWarnings.Count: 0 } );
                    await loaded.SaveAsync( copy );
                    loaded = await ReviewProject.LoadAsync( copy );
                    await loaded.SaveAsync( copy );
                    await using var saved = await ZipFile.OpenReadAsync( copy );
                    using var document = await JsonDocument.ParseAsync( await saved.GetEntry( "project.json" )!.OpenAsync() );
                    Check( document.RootElement.GetProperty( "Version" ).GetInt32() == ReviewProject.CurrentVersion && document.RootElement.GetProperty( "FutureOptionalData" ).GetProperty( "nested" )[ 1 ].GetString() == "Unicode čćж" );
                    await using var stream = await saved.GetEntry( "extensions/future.bin" )!.OpenAsync();
                    using var memory = new MemoryStream();
                    await stream.CopyToAsync( memory );
                    Check( memory.ToArray().SequenceEqual( attachment ) );
                    Check( loaded.Reviewed.Contains( "reviewed" ) && loaded.PageMapping.Offset == 4 && loaded.After!.Resources.All( r => project.After.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } );
        // Introduced by cb85e58d "Preserve project compatibility data and protect recovered inputs" (no issue cited): a
        // recovered project refuses saving over its input or a symlink alias of it and allows an explicit copy. Issue #512
        // (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson fixture.
        await Test( "Project compatibility recovery protects its input and symlink aliases while allowing an explicit copy",
            async () =>
            {
                var directory = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString() );
                Directory.CreateDirectory( directory );
                var path = Path.Combine( directory, "future-workspace.bookproof" );
                var copy = Path.Combine( directory, "copy.bookproof" );
                try
                {
                    var project = new ReviewProject
                    {
                        After = await Html( "<p>Book</p>" ),
                        Reviewed = [ "retained" ]
                    };
                    await project.SaveAsync( path );
                    var original = await RewriteProjectJson( path, node => node[ "Workspace" ]![ "UnknownViewPreference" ] = 17 );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.RequiresCompatibilityCopy && loaded.LoadWarnings.Last().Contains( "different filename" ) && loaded.Reviewed.Contains( "retained" ) );
                    var destinations = new List<string>
                    {
                        path,
                        Path.Combine( directory, ".", Path.GetFileName( path ) )
                    };
                    if ( !OperatingSystem.IsWindows() )
                    {
                        var alias = Path.Combine( directory, "alias.bookproof" );
                        File.CreateSymbolicLink( alias, path );
                        destinations.Add( alias );
                    }
                    foreach ( var destination in destinations )
                    {
                        var rejected = false;
                        try
                        {
                            await loaded.SaveAsync( destination );
                        }
                        catch ( InvalidOperationException ex )
                        {
                            rejected = ex.Message.Contains( "compatibility copy" );
                        }
                        Check( rejected && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( original ) && !Directory.GetFiles( directory, "*.tmp" ).Any() );
                    }
                    await loaded.SaveAsync( copy );
                    var restored = await ReviewProject.LoadAsync( copy );
                    Check( !restored.RequiresCompatibilityCopy && restored.Reviewed.Contains( "retained" ) && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( original ) );
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } );
        // Issue #498 (TD-51): saved workspaces are read against their nullable annotations. Optional members default, an
        // unreadable list entry is dropped alone, and a required member that is null makes the workspace settings invalid
        // without changing the saved bytes. Issue #512 (TD-65): RewriteWorkspace rewrites the manifest through the
        // asynchronous RewriteProjectJson fixture. Issue #502 (TD-55): ReopenWithInvalidWorkspace owns the invalid
        // settings check that the saved docking check shares.
        await Test( "A saved workspace that omits optional members restores their defaults, drops only unreadable entries and is invalid when a member its annotation requires is null",
            async () =>
            {
                const string body = "<p>First mark</p>";
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    var book = await Html( body );
                    var document = book.Documents.Single().Path;
                    var mark = BookBookmarks.Create( BookSide.Revision, document, book.Documents.Single().Serialize(), 0, 4 );
                    await new ReviewProject
                    {
                        After = book,
                        Reviewed = [ "kept" ]
                    }.SaveAsync( path );

                    JsonObject Entry( Action<JsonObject> change )
                    {
                        var entry = JsonSerializer.SerializeToNode( mark, ValidationProfile.JsonOptions.GetTypeInfo<BookBookmark>() )!.AsObject();
                        change( entry );
                        return entry;
                    }

                    await RewriteWorkspace( path,
                        workspace =>
                        {
                            foreach ( var optional in new[]
                                     {
                                         "TypographyCorrections", "Docking", "ToolLayout", "Annotations", "ProofingExclusions", "PinnedDocuments", "PrintProfile"
                                     } )
                            {
                                workspace.Remove( optional );
                            }

                            workspace[ "Bookmarks" ] = new JsonArray( Entry( _ =>
                                {
                                } ),
                                null,
                                Entry( entry => entry.Remove( "Excerpt" ) ),
                                Entry( entry => entry[ "Path" ] = null ),
                                Entry( entry => entry[ "Unknown" ] = 1 ) );
                        } );
                    var loaded = await ReviewProject.LoadAsync( path );
                    Check( loaded.LoadWarnings.Count == 0 && loaded.Workspace.Bookmarks is [ { } restored ] && restored.Id == mark.Id && restored.Excerpt == mark.Excerpt
                           && loaded.Workspace.Annotations.IsEmpty && loaded.Workspace.TypographyCorrections is { Language: "" } && loaded.Reviewed.Contains( "kept" ),
                        "Omitted optional members or unreadable entries changed the restored workspace: " + string.Join( "; ", loaded.LoadWarnings ) );

                    loaded = await ReopenWithInvalidWorkspace( path, workspace => workspace[ "OpenDocuments" ] = null );
                    Check( loaded.Workspace.Bookmarks.Count == 0 && loaded.After is not null && loaded.Reviewed.Contains( "kept" ),
                        "Invalid workspace settings kept their bookmarks or lost the book and its review decisions" );
                }
                finally
                {
                    File.Delete( path );
                }
            } );
        // Issue #170 (CODE-08): the source editor goes to a line and a matching tag; this protects exact lines, Unicode
        // and paired XML tags without modifying the source.
        await Test( "Source navigation resolves exact lines Unicode and paired XML tags without modifying source",
            () =>
            {
                const string text = "<r>\r\n<p title='>'>😀<b>text</b></p>\r<x/>\n</r>";
                Check( SourceNavigation.AtLine( text, 2 ).Offset == 5 );
                Check( SourceNavigation.AtLine( text, 2, 15 ).Column == 14, "Caret must not split an emoji scalar" );
                Check( SourceNavigation.AtLine( text, 3 ).Offset == text.IndexOf( "<x/>", StringComparison.Ordinal ) );
                foreach ( var position in new[]
                         {
                             ( 0, 1 ),
                             ( 5, 1 ),
                             ( 1, 99 )
                         } )
                {
                    var rejected = false;
                    try
                    {
                        SourceNavigation.AtLine( text, position.Item1, position.Item2 );
                    }
                    catch ( InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected );
                }
                var open = text.IndexOf( "<p", StringComparison.Ordinal );
                var close = text.IndexOf( "</p>", StringComparison.Ordinal );
                var paired = SourceNavigation.MatchingTag( text, open + 3 );
                Check( paired.Range == new SourceSpan( close, 4 ) && paired.Name == "p" );
                Check( SourceNavigation.MatchingTag( text, close ).Range == new SourceSpan( open, text.IndexOf( "😀", StringComparison.Ordinal ) - open ) );
                var empty = SourceNavigation.MatchingTag( text, text.IndexOf( "<x/>", StringComparison.Ordinal ) );
                Check( empty.Empty && text.Substring( empty.Range.Offset, empty.Range.Length ) == "<x/>" );
                const string nested = "<q:r xmlns:q='urn:test'><!-- <bad/> --><![CDATA[<bad/>]]><q:r>x</q:r></q:r>";
                var target = SourceNavigation.MatchingTag( nested, nested.IndexOf( ">x<", StringComparison.Ordinal ) + 1 );
                Check( target.Name == "q:r" && nested.Substring( target.Range.Offset, target.Range.Length ) == "</q:r>" );
                var invalid = false;
                try
                {
                    SourceNavigation.MatchingTag( "<r><b></r>", 3 );
                }
                catch ( XmlException )
                {
                    invalid = true;
                }
                Check( invalid );
                Canceled( () => SourceNavigation.MatchingTag( text, 0, new CancellationToken( true ) ) );
                return Task.CompletedTask;
            } );
        // Issue #170 (CODE-08): the source editor navigates to referenced resources; this protects parsed XML, HTML and
        // CSS references instead of lookalikes in comments or strings.
        await Test( "Source navigation parses XML HTML and CSS references rather than comment or string lookalikes",
            () =>
            {
                const string xml = "<r>\r\n<a href = 'next.xhtml?x=1&amp;y=2#n' title='>'>go</a><!-- href='fake' --></r>";
                var link = SourceNavigation.ReferenceAt( xml, xml.IndexOf( "next", StringComparison.Ordinal ) );
                Check( link.Value == "next.xhtml?x=1&y=2#n" && xml.Substring( link.Range.Offset, link.Range.Length ) == "next.xhtml?x=1&amp;y=2#n" );
                const string html = "<HTML><body><A HREF=next.xhtml#p>next<script>const x=\"href='fake'\";</script>";
                Check( SourceNavigation.ReferenceAt( html, html.IndexOf( "next.xhtml", StringComparison.Ordinal ), html: true ).Value == "next.xhtml#p" );
                const string css = "/* url(fake) */ a{content:'url(fake)';background:url( '../images/a b.png' )} @import \"theme.css\";";
                Check( SourceNavigation.ReferenceAt( css, css.IndexOf( "../images", StringComparison.Ordinal ), css: true ).Value == "../images/a b.png" );
                Check( SourceNavigation.ReferenceAt( css, css.IndexOf( "theme.css", StringComparison.Ordinal ), css: true ).Value == "theme.css" );
                foreach ( var tuple in new[]
                         {
                             ( "<r xml:base='other/'><a href='next'/></r>", "next", false, false ),
                             ( "<a href='one' href='two'>x", "one", false, true ),
                             ( css, "fake", true, false ),
                             ( html, "fake", false, true ),
                             ( "a{background:url(a\\20 b.png)}", "a\\20", true, false )
                         } )
                {
                    var rejected = false;
                    try
                    {
                        SourceNavigation.ReferenceAt( tuple.Item1, tuple.Item1.IndexOf( tuple.Item2, StringComparison.Ordinal ), tuple.Item3, tuple.Item4 );
                    }
                    catch ( InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected, tuple.Item1 );
                }
                return Task.CompletedTask;
            } );
        // Issue #170 (CODE-08): navigation goes to referenced resources across tabs; this protects targets limited to
        // loaded book resources and unambiguous current IDs.
        await Test( "Source navigation resolves only loaded book resources and unambiguous current IDs",
            async () =>
            {
                var book = await Html( "<p id='a'>Text</p>" );
                var path = book.AllDocuments.Single().Path;
                book.Resources[ "folder/other file.xhtml" ] = [ .. "<r id='a b'/>"u8 ];
                Check( SourceNavigation.Resolve( book, path, "#a" ) == new LocalSourceTarget( path, "a" ) );
                Check( SourceNavigation.Resolve( book, path, "folder/other%20file.xhtml#a%20b" ) == new LocalSourceTarget( "folder/other file.xhtml", "a b" ) );
                foreach ( var value in new[]
                         {
                             "https://example.com/",
                             "//example.com/x",
                             "data:text/plain,x",
                             "javascript:alert(1)",
                             "file:///tmp/a",
                             "../escape.xhtml",
                             "/root.xhtml",
                             "missing.xhtml",
                             " #a",
                             "folder%2F..%2F..%2Fescape"
                         } )
                {
                    var rejected = false;
                    try
                    {
                        SourceNavigation.Resolve( book, path, value );
                    }
                    catch ( InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected, value );
                }
                const string text = "<r>\r\n<p id='a b' title='>'>Text</p></r>";
                var range = SourceNavigation.FindId( text, "a b" );
                Check( text.Substring( range.Offset, range.Length ) == "<p id='a b' title='>'>" );
                Check( SourceNavigation.FindId( "<HTML><P ID=foo>hello", "foo", html: true ).Offset == 6 );
                foreach ( var source in new[] { "<r/>", "<r><p id='a'/><p id='a'/></r>" } )
                {
                    var rejected = false;
                    try
                    {
                        SourceNavigation.FindId( source, "a" );
                    }
                    catch ( InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected );
                }
            } );
        await Test( "Workspace axes and source locations stay independent",
            () =>
            {
                var state = WorkspaceState.ForPreview( "pdf" );
                var original = state.ViewFor( BookSide.Original, "a.xhtml" );
                original.Position = new( BookSide.Original, "a.xhtml", "p12", 8 );
                original.SelectionStart = 9;
                state.Editor = EditorView.Code;
                Check( state is { Mode: WorkMode.Compare, ThreeWay: true } );
                Check( state is { Scope: BookViewScope.EntireEpub, Flow: DocumentFlow.Continuous } );
                state.Mode = WorkMode.Edit;
                state.Scope = BookViewScope.CurrentHtml;
                Check( ReferenceEquals( original, state.ViewFor( BookSide.Original, "a.xhtml" ) ) );
                Check( state.ViewFor( BookSide.Revision, "a.xhtml" ).SelectionStart == 0 );
                Check( original.Position.ElementId == "p12" && original.SelectionStart == 9 );
                Check( WorkspaceState.ForPreview( "split" ).Editor == EditorView.Split );
                return Task.CompletedTask;
            } );
        await Test( "Markup and chapter splits do not create lexical changes",
            async () =>
            {
                var a = await Html( "<p>Ovo je <i>isti</i> tekst.</p>" );
                var b = await Html( "<section class='chapter'><h1>Ovo je <em>isti</em> tekst.</h1></section>" );
                Check( Compare( a, b ).Changes.Count == 0 );
            } );
        await Test( "Inline tag boundaries do not split words", async () => Check( Compare( await Html( "<p>filo<i>zofija</i></p>" ), await Html( "<p>filozofija</p>" ) ).Changes.Count == 0 ) );
        await Test( "NFC and decomposed Unicode compare equal", async () => Check( Compare( await Html( "<p>c\u0301</p>" ), await Html( "<p>ć</p>" ) ).Changes.Count == 0 ) );
        await Test( "NBSP, wrapping and ordinary spaces compare equal", async () => Check( Compare( await Html( "<p>Ovo&nbsp;je\n tekst.</p>" ), await Html( "<p>Ovo je tekst.</p>" ) ).Changes.Count == 0 ) );
    }

    /// <summary>Rewrites the workspace of the project saved at <paramref name="path"/> and returns the bytes of the rewritten file.</summary>
    private static Task<byte[]> RewriteWorkspace( string path, Action<JsonObject> change ) =>
        RewriteProjectJson( path, node => change( node[ "Workspace" ]!.AsObject() ) );

    /// <summary>
    /// Reopens the project saved at <paramref name="path"/> after <paramref name="damage"/> changed its workspace, checking that the
    /// project reports invalid workspace settings and needs a compatibility copy while the damaged file keeps its bytes.
    /// </summary>
    private static async Task<ReviewProject> ReopenWithInvalidWorkspace( string path, Action<JsonObject> damage )
    {
        var bytes = await RewriteWorkspace( path, damage );
        var loaded = await ReviewProject.LoadAsync( path );
        Check( loaded.LoadWarnings.Contains( ErrorText.InvalidWorkspaceSettings ) && loaded.RequiresCompatibilityCopy
            && ( await File.ReadAllBytesAsync( path ) ).SequenceEqual( bytes ),
            "Damaged workspace settings were restored instead of reported" );
        return loaded;
    }
}
