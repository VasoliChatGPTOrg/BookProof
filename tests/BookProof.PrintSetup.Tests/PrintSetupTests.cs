using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Localization;
using Xunit;

[ assembly: AvaloniaTestIsolation( AvaloniaTestIsolationLevel.PerTest ) ]

namespace Vipl.BookProof.PrintSetup.Tests;

public sealed partial class PrintSetupTests
{
    private readonly PrintSetupModule _module = new();

    private void LoadPrintStyles()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        Application.Current!.Styles.Add( _module.CreateStyles() );
    }

    // #700 and #521: both hosts can change language without the optional Print workspace or the desktop engine.
    // The registry composes setting, choice and help keys at run time, so a missing entry must fail this package.
    [ Fact ]
    public async Task SerbianPrintCatalogs()
    {
        await SerbianCatalogChecks.Verify( _module.Texts );
    }

    // #658 and #700. The same portable profile and paper choices survive a new host without Studio or a desktop engine.
    [ Fact ]
    public async Task PortableSettingsSurviveNewHost()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-print-settings" );
        try
        {
            var path = Path.Combine( directory.FullName, "appearance.json" );
            ServiceProvider OpenHost() => ModuleComposition.Build( new ServiceCollection().AddSingleton<IWorkspacePreferences>( new Preferences( path ) ), [ _module ] );
            var profile = PrintProfiles.Create( PrintProfiles.NewId(), "Proof copy" );
            var paper = PaperCatalog.All.First( format => !format.IsCustom ).Id;
            await using ( var first = OpenHost() )
            {
                Assert.True( first.GetRequiredService<PrintProfileStore>().Write( [ profile ] ), "Keep a portable print profile" );
                first.GetRequiredService<PaperFavorites>().SetFavorite( paper, true );
                UseSizes( first.GetRequiredService<PaperRecents>() );
            }

            await using var reopened = OpenHost();
            Assert.True( reopened.GetRequiredService<PrintProfileStore>().Read().Single().Id == profile.Id, "Reload the print profile in another host" );
            Assert.True( reopened.GetRequiredService<PaperFavorites>().Contains( paper ), "Reload the favorite paper in another host" );
            Assert.Equal( [ "custom:170000x240000", "B7", "JIS-B5", "SRA3", "DL" ], reopened.GetRequiredService<PaperRecents>().Ids );
        }
        finally
        {
            directory.Delete( true );
        }

        return;

        // #415: "recently used"; "persistence". The latest five sizes, each once, are kept with their latest use first. The
        // menu always offers the common formats, so choosing one of them takes no place among the recent ones, and a text
        // that names no size is not kept.
        static void UseSizes( PaperRecents recents )
        {
            foreach ( var size in new[]
            {
                "C5", "JIS-B5", "DL", "SRA3", "JIS-B5", "B7", "A4", "custom:170000x240000", "custom:170000x240000", "foolscap"
            } )
            {
                recents.Use( size );
            }
        }
    }

    // #700 and #443. Reopening a profile menu must observe saved presets without issuing a command.
    // #701 ("a clear user-visible command in the Print workspace") adds the import of an OPF file between the two file commands.
    [ Fact ]
    public void ProfileMenuTracksPresetsAndLocale()
    {
        ImmutableArray<PrintProfile> presets = [];
        List<string> invoked = [];
        PrintProfileMenu profileMenu = new( () => presets,
            preset => invoked.Add( preset.Id ),
            () => invoked.Add( "import" ),
            () => invoked.Add( "metadata" ),
            () => invoked.Add( "cover" ) );
        Assert.True( profileMenu.Choices().Count == 3, "An empty menu offers both imports and the cover" );
        presets = [ PrintProfiles.Create( PrintProfiles.NewId(), "My profile" ) ];
        var optionsBeforeLanguageChange = profileMenu.Choices();
        Assert.True( optionsBeforeLanguageChange[ 0 ].Label == presets[ 0 ].Name && invoked.Count == 0, "A saved preset is offered first without applying it" );
        foreach ( var choice in optionsBeforeLanguageChange )
        {
            choice.Run();
        }

        Assert.True( invoked.SequenceEqual( [ presets[ 0 ].Id, "import", "metadata", "cover" ] ), "Each menu item runs its own action once" );
        foreach ( var language in new[] { "en", "sr-Latn", "sr-Cyrl" }

        )
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
            // #700 and #521. An existing menu follows all three interface languages before the next opening.
            Assert.True( profileMenu.Choices().Select( choice => choice.Label ).SequenceEqual( [ presets[ 0 ].Name, PrintSetupText.PrintProfileImport, PrintSetupText.PrintProfileImportMetadata, PrintSetupText.PrintProfileEmbedCover ] ),
                $"Print menu language in {language}" );
            Assert.True( PrintSettingRegistry.All.All( HasCaptions ), $"Setting labels and help in {language}" );
            Assert.True( Enum.GetValues<PrintSettingCategory>().All( category => PrintSettingText.Category( category ).Length > 0 ), $"Category names in {language}" );
            // #442 (5d4d26fc) and #700: the same bindings get fresh captions even when the layout that places them is absent.
            var commands = PrintRibbonCommands.Create();
            Assert.True( commands.Select( command => command.Binding ).SequenceEqual( PrintRibbons.Commands ), $"Ribbon bindings in {language}" );
            Assert.True( commands.Single( command => command.Id == "print-profile" ).Title == _module.Texts.GetString( "PrintCommandProfile", CultureInfo.CurrentUICulture ), $"Current profile command language in {language}" );
        }
    }

    // #442, #700. Print placements keep accessible titles without a desktop window, and a disabled one can still explain itself. Issue #418
    // ("native print dialog", "copies"): Print and the copies said here that they wait for a printer until there was one; no command
    // waits for a missing part of the application now, so the tip is the one the host describes the command with.
    [ AvaloniaFact ]
    public void PrintRibbonUsesHostButtonsAndDescriptions()
    {
        LoadPrintStyles();
        Dictionary<string, Control> fields = new();
        Button large = new();
        Button small = new();
        Button icon = new();
        PrintRibbonView ribbon = new( () => throw new InvalidOperationException(),
            fields.Add,
            _ => large,
            _ => small,
            _ => icon,
            ( _, _ ) => throw new InvalidOperationException(),
            ( _, _ ) => throw new InvalidOperationException(),
            ( _, title, _ ) => title );
        Assert.Same( large, ribbon.Create( new( "print-contents", PrintRibbonSize.Large ) ) );
        Assert.Same( small, ribbon.Create( new( "print-toc-detection", PrintRibbonSize.Small ) ) );
        Assert.Equal( ribbon.Commands[ "print-toc-detection" ].Title, AutomationProperties.GetName( small ) );
        Assert.Same( icon, ribbon.Create( new( "print-document", PrintRibbonSize.Icon ) ) );
        Assert.Equal( ribbon.Commands[ "print-document" ].Title, ToolTip.GetTip( icon ) );
        Assert.True( ToolTip.GetShowOnDisabled( icon ) );

        ribbon.Create( new( "print-copies", PrintRibbonSize.Field ) );
        var copies = Assert.IsType<NumericUpDown>( fields[ "print-copies" ] );
        var command = ribbon.Commands[ "print-copies" ];
        Assert.Equal( command.Title, AutomationProperties.GetName( copies ) );
        Assert.Equal( command.Title, ToolTip.GetTip( copies ) );
        Assert.Same( small, ribbon.Decorate( "unrelated", small ) );
        Assert.Equal( ribbon.Commands[ "print-toc-detection" ].Title, AutomationProperties.GetName( small ) );
    }

    // #702. Delay completion of the full render by observing the panel inside the host.
    // A first-pass failure must still reach the complete spine, and a draft must never be current.
    [ AvaloniaTheory ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public async Task OpeningPagesPrecedeTheCompleteBook( bool failOpening )
    {
        var host = await LongBookHostAsync();
        using var workspace = new PrintWorkspace( host );
        var sheets = PreviewSheets( 1 );
        PrintArtifacts opening = new( [ 1 ], [], 1, 100, 100, sheets, [], [] );
        var complete = opening with
        {
            PagesPdf = [ 2 ]
        };
        List<int> requests = [];
        var partial = false;
        host.Render = snapshot =>
        {
            requests.Add( snapshot.ReadingOrder.Length );
            if ( snapshot.ReadingOrder.Length == 1 )
                return failOpening ? throw new InvalidDataException() : opening;

            var panel = workspace.PrintPreview;
            partial = panel.Stale && panel.Artifacts == opening && panel.StatusText == PrintSetupText.PrintPreviewPartial;
            return complete;
        };

        workspace.QueuePrintPreview();
        await workspace.PrintPreviewTask;
        Assert.Equal( [ 1, 2 ], requests );
        Assert.Equal( !failOpening, partial );
        Assert.Same( complete, workspace.PrintPreview.Artifacts );
        Assert.False( workspace.PrintPreview.Stale );
    }

    // #702. Reprioritize a second chapter while the full layout is pending. A page selected
    // in the provisional layout must follow its source when pagination changes underneath it.
    [ AvaloniaFact ]
    public async Task LatestRequestedPositionWinsDuringPagination()
    {
        var host = await LongBookHostAsync();
        using var workspace = new PrintWorkspace( host );
        var sheets = PreviewSheets( 3 );
        PrintPosition first = new( "a.xhtml", "a" );
        PrintPosition next = new( "b.xhtml", "b" );

        PrintArtifacts draft = new( [ 1 ], [], 2, 100, 100, sheets, [], [] )
        {
            PageSources = [ [ next ], [ next ] ]
        };
        var complete = draft with
        {
            PagesPdf = [ 2 ],
            PageCount = 3,
            PageSources = [ [ first ], [ next ], [ next ] ]
        };
        // #702. Limiting traversal must leave the entire EPUB available, including off-range resources.
        var before = await host.Session.CaptureRevisionWithDraftsAsync( TestContext.Current.CancellationToken );
        var resources = before.Resources.ToDictionary( item => item.Key, item => item.Value.ToArray() );
        List<BookSnapshot> snapshots = [];
        TaskCompletionSource fullStarted = new( TaskCreationOptions.RunContinuationsAsynchronously );
        TaskCompletionSource<PrintArtifacts> full = new( TaskCreationOptions.RunContinuationsAsynchronously );
        host.RenderAsyncOverride = ( snapshot, _ ) =>
        {
            snapshots.Add( snapshot );
            if ( snapshot.ReadingOrder.Length == 1 )
            {
                return Task.FromResult( snapshot.ReadingOrder[ 0 ] == first.Path ? draft with
                {
                    PageSources = [ [ first ], [ first ] ]
                } : draft );
            }

            fullStarted.SetResult();
            return full.Task;
        };

        workspace.QueuePrintPreview();
        await fullStarted.Task.WaitAsync( TimeSpan.FromSeconds( 10 ), TestContext.Current.CancellationToken );
        host.Session.Workspace.ActivePath = next.Path;
        workspace.QueuePrintPreview();
        Assert.Same( draft, workspace.PrintPreview.Artifacts );
        workspace.RunPrintPreviewCommand( PrintPreviewCommand.Previous );
        Assert.Equal( 1, workspace.PrintPreview.View.Page );
        workspace.RunPrintPreviewCommand( PrintPreviewCommand.Next );
        Assert.Same( draft, workspace.PrintPreview.Artifacts );
        // #702. A delayed request for the previous chapter must lose to a click on
        // another visible page, even if the renderer finishes after cancellation.
        TaskCompletionSource<PrintArtifacts> delayed = new();
        var previous = CancellationToken.None;
        host.RenderAsyncOverride = ( snapshot, token ) =>
        {
            snapshots.Add( snapshot );
            previous = token;
            return delayed.Task;
        };
        workspace.RunPrintPreviewCommand( PrintPreviewCommand.Previous );
        Assert.True( previous.CanBeCanceled );
        Assert.False( previous.IsCancellationRequested );
        workspace.PrintPreview.Change( ( view, plan ) => plan.Go( view, 1 ) );
        Assert.True( previous.IsCancellationRequested );
        delayed.SetResult( complete );
        await Task.Yield();
        Assert.Same( draft, workspace.PrintPreview.Artifacts );
        full.SetResult( complete );
        await workspace.PrintPreviewTask;
        var requests = snapshots.Select( snapshot => string.Join( ",", snapshot.ReadingOrder ) );
        Assert.Equal( [ "a.xhtml", "a.xhtml,b.xhtml", "b.xhtml", "a.xhtml", "b.xhtml", "a.xhtml" ], requests );
        Assert.Equal( 2, workspace.PrintPreview.View.Page );
        var after = await host.Session.CaptureRevisionWithDraftsAsync( TestContext.Current.CancellationToken );
        Assert.Equal( before.ReadingOrder.AsSpan(), after.ReadingOrder.AsSpan() );
        foreach ( var snapshot in snapshots.Append( after ) )
        {
            Assert.Equal( resources.Count, snapshot.Resources.Count );
            foreach ( var ( path, bytes ) in resources )
            {
                Assert.Equal( bytes.AsSpan(), snapshot.Resources[ path ].AsSpan() );
            }
        }
        Assert.False( workspace.PrintPreview.Stale );
    }

    // #702. Navigating back to an old partial chapter during a profile change must
    // request it in the new layout, even when the old page still shows the same text.
    [ AvaloniaFact ]
    public async Task ReflowUsesTheLatestPositionInTheNewProfile()
    {
        var host = await LongBookHostAsync();
        using var workspace = new PrintWorkspace( host );
        PrintPosition first = new( "a.xhtml", "a" );
        PrintArtifacts old = new( [ 1 ], [], 1, 100, 100, PreviewSheets( 1 ), [], [] )
        {
            PageSources = [ [ first ] ]
        };
        var updated = old with
        {
            PagesPdf = [ 2 ]
        };
        TaskCompletionSource fullStarted = new( TaskCreationOptions.RunContinuationsAsynchronously );
        TaskCompletionSource nextStarted = new( TaskCreationOptions.RunContinuationsAsynchronously );
        TaskCompletionSource<PrintArtifacts> pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
        host.RenderAsyncOverride = ( snapshot, token ) =>
        {
            if ( snapshot.ReadingOrder.Length == 1 )
                return Task.FromResult( old );
            fullStarted.SetResult();
            return pending.Task.WaitAsync( token );
        };
        workspace.QueuePrintPreview();
        await fullStarted.Task.WaitAsync( TimeSpan.FromSeconds( 10 ), TestContext.Current.CancellationToken );
        Assert.Same( old, workspace.PrintPreview.Artifacts );

        StateGutter( host, 13m );
        host.Session.Workspace.ActivePath = "b.xhtml";
        host.RenderAsyncOverride = ( snapshot, token ) =>
        {
            if ( snapshot.ReadingOrder.Length == 1 && snapshot.ReadingOrder[ 0 ] == first.Path )
                return Task.FromResult( updated );
            nextStarted.TrySetResult();
            return pending.Task.WaitAsync( token );
        };
        workspace.QueuePrintPreview();
        await nextStarted.Task.WaitAsync( TimeSpan.FromSeconds( 10 ), TestContext.Current.CancellationToken );
        host.Session.Workspace.ActivePath = first.Path;
        workspace.QueuePrintPreview();
        Assert.Same( updated, workspace.PrintPreview.Artifacts );
        Assert.True( workspace.PrintPreview.Stale );
        pending.SetResult( updated );
        await workspace.PrintPreviewTask;
        Assert.False( workspace.PrintPreview.Stale );
    }

    // #702. Moving within one pending chapter changes the target page without restarting pagination.
    [ AvaloniaFact ]
    public async Task PendingChapterFollowsTheLatestBlock()
    {
        var host = await LongBookHostAsync();
        using var workspace = new PrintWorkspace( host );
        const string path = "b.xhtml";
        var state = host.Session.Workspace;
        state.ActivePath = path;
        var view = state.ViewFor( BookSide.Revision, path );
        view.Position = new( BookSide.Revision, path, "first" );
        TaskCompletionSource started = new( TaskCreationOptions.RunContinuationsAsynchronously );
        TaskCompletionSource<PrintArtifacts> pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var chapters = 0;
        host.RenderAsyncOverride = ( snapshot, token ) =>
        {
            var render = pending.Task.WaitAsync( token );
            if ( snapshot.ReadingOrder.Length != 1 )
                return render;
            chapters ++;
            started.TrySetResult();
            return render;
        };

        workspace.QueuePrintPreview();
        await started.Task.WaitAsync( TimeSpan.FromSeconds( 10 ), TestContext.Current.CancellationToken );
        view.Position = new( BookSide.Revision, path, "latest" );
        workspace.QueuePrintPreview();
        pending.SetResult( new( [ 1 ], [], 2, 100, 100, PreviewSheets( 2 ), [], [] )
        {
            PageSources = [ [ new( path, "first" ) ], [ new( path, "latest" ) ] ]
        } );
        await workspace.PrintPreviewTask;
        Assert.Equal( 1, chapters );
        Assert.Equal( 1, workspace.PrintPreview.View.Page );
    }

    // #688, "preview readiness", from #591: "In one capture, the window status bar still says 'Preparing…' after the preview
    // has finished." The line follows a preview command through the partial print to the complete one, and to a failure. It
    // leaves alone what has been reported while the print was still awaited.
    [ AvaloniaFact( DisplayName = "The status line follows a preview command to the print it waits for and keeps what has been reported since" ) ]
    public async Task StatusFollowsTheAwaitedPrint()
    {
        var host = await LongBookHostAsync();
        using var workspace = new PrintWorkspace( host );
        var panel = workspace.PrintPreview;
        PrintArtifacts print = new( [ 1 ], [], 2, 100, 100, PreviewSheets( 2 ), [], [] );
        Queue<TaskCompletionSource<PrintArtifacts>> renders = [];
        TaskCompletionSource asked = new();
        host.RenderAsyncOverride = ( _, token ) =>
        {
            TaskCompletionSource<PrintArtifacts> render = new();
            renders.Enqueue( render );
            asked.SetResult();
            return render.Task.WaitAsync( token );
        };

        workspace.QueuePrintPreview();
        workspace.RunPrintPreviewCommand( PrintPreviewCommand.Guides );
        Assert.Equal( PrintSetupText.PrintPreviewPreparing, host.Status );
        ( await AskedAsync() ).SetResult( print );
        var complete = await AskedAsync();
        Assert.Equal( PrintSetupText.PrintPreviewPartial, host.Status );
        complete.SetResult( print );
        await workspace.PrintPreviewTask;
        Assert.StartsWith( ControlsText.Format( PrintSetupText.PrintPreviewPageOf, 1, 2 ), host.Status );
        Assert.Equal( panel.StatusText, host.Status );

        // A report from elsewhere stays, although the command before it waited for this print.
        var next = await ChangedAsync( 11m );
        Assert.EndsWith( PrintSetupText.PrintPreviewUpdating, host.Status );
        host.Report( "Saved" );
        next.SetResult( print );
        await workspace.PrintPreviewTask;
        Assert.Equal( "Saved", host.Status );

        ( await ChangedAsync( 12m ) ).SetException( new InvalidDataException( "No pages" ) );
        await workspace.PrintPreviewTask;
        Assert.Equal( ControlsText.Format( PrintSetupText.PrintPreviewFailed, "No pages" ), host.Status );
        return;

        async Task<TaskCompletionSource<PrintArtifacts>> AskedAsync()
        {
            await asked.Task.WaitAsync( TimeSpan.FromSeconds( 10 ), TestContext.Current.CancellationToken );
            asked = new();
            return renders.Dequeue();
        }

        // Changes the profile, runs a preview command while the complete print of the new profile is awaited, and returns that print.
        async Task<TaskCompletionSource<PrintArtifacts>> ChangedAsync( decimal gutter )
        {
            StateGutter( host, gutter );
            workspace.QueuePrintPreview();
            ( await AskedAsync() ).SetException( new InvalidDataException() );
            var render = await AskedAsync();
            workspace.RunPrintPreviewCommand( PrintPreviewCommand.Guides );
            return render;
        }
    }

    /// <summary>Changes the profile of the project, which the next print is laid out with.</summary>
    private static void StateGutter( PreviewHost host, decimal gutter )
    {
        host.Settings.Change( PrintProfiles.Edit( host.Settings.Profile, "gutter", PrintSettingValue.Of( gutter ) ), "Gutter" );
        host.Session.Workspace.PrintProfile = PrintProfileFile.Serialize( host.Settings.Profile );
    }

    private async Task<PreviewHost> LongBookHostAsync()
    {
        LoadPrintStyles();
        PreviewHost host = new( new PrintSettingsPanel( new NameScope(), new Favorites() ) )
        {
            Options =
            {
                RefreshMilliseconds = 0
            }
        };
        host.Session.SetBook( BookSide.Revision, await LongBookAsync() );
        return host;
    }

    internal static PrintImpositionPlan PreviewSheets( int pages ) =>
        PrintImpositionPlan.Create( pages, 100, 100, new( PrintImpositionKind.Sequential, 0, PrintSheetDuplex.Off, 0, 0, 0, 0, 0, false ) );

    internal static async Task<Book> LongBookAsync()
    {
        using MemoryStream bytes = new();
        await using ( ZipArchive archive = new( bytes, ZipArchiveMode.Create, true ) )
        {
            Add( "META-INF/container.xml", "<container><rootfiles><rootfile full-path='book.opf'/></rootfiles></container>" );
            Add( "book.opf", """
                <package xmlns="http://www.idpf.org/2007/opf" version="3.0">
                  <manifest>
                    <item id="a" href="a.xhtml" media-type="application/xhtml+xml"/>
                    <item id="b" href="b.xhtml" media-type="application/xhtml+xml"/>
                  </manifest>
                  <spine><itemref idref="a"/><itemref idref="b"/></spine>
                </package>
                """ );
            Add( "a.xhtml", "<html><body>First</body></html>" );
            Add( "b.xhtml", $"<html><body>{new string( 'x', 140_000 )}</body></html>" );

            void Add( string path, string content )
            {
                using StreamWriter writer = new( archive.CreateEntry( path ).Open() );
                writer.Write( content );
            }
        }

        return await Book.LoadBytesAsync( "preview.epub", bytes.ToArray() );
    }

    [ AvaloniaFact ]
    public void PreviewSurvivesLayoutChanges()
    {
        LoadPrintStyles();
        PreviewHost host = new( new PrintSettingsPanel( new NameScope(), new Favorites() ) );
        using var workspace = new PrintWorkspace( host );
        var panel = workspace.PrintPreview;
        StackPanel stack = new();
        stack.Children.Add( panel );
        Assert.Same( panel, workspace.PreparePreviewPane() );
        Assert.Empty( stack.Children );
        Border frame = new()
        {
            Child = panel
        };
        Assert.Same( panel, workspace.PreparePreviewPane() );
        Assert.Null( frame.Child );
        ContentControl content = new()
        {
            Content = panel
        };
        Assert.Same( panel, workspace.PreparePreviewPane() );
        Assert.Null( content.Content );
        Assert.Equal( PrintSetupText.PrintPreviewNeedsDesktop, panel.Message );

        var commands = PrintRibbonCommands.Create();
        Dictionary<string, bool> toggles = new();
        List<PrintRibbonCommand> availability = [];
        workspace.RefreshPreviewCommands( commands, toggles.Add, availability.Add );
        Assert.Equal( "print-compare", Assert.Single( availability ).Id );
        Assert.Equal( commands.Where( command => command is { Checkable: true, Binding.Preview: not null } ).Select( command => command.Id ), toggles.Keys );
        Assert.Equal( panel.View.Guides, toggles[ "print-margin-guides" ] );
    }

    // #700 and #677: a host can replace a saved metric without changing the defaults for other views.
    [ AvaloniaFact ]
    public void PreviewRespectsHostMetrics()
    {
        LoadPrintStyles();
        Border host = new();
        var gap = StudioLayout.Number( "PrintPreview.UnitGap" );
        host.Resources[ "Studio.Layout.PrintPreview.UnitGap" ] = gap + 1;
        Assert.True( StudioLayout.Number( "PrintPreview.UnitGap", host ) == gap + 1
            && StudioLayout.Number( "PrintPreview.UnitGap" ) == gap, "Preview layout respects a host override" );
        // #446 and #591: the host supplies the cache limits and the preview must work before an engine produces a PDF.
        PrintPreviewOptions options = new();
        Assert.True( options.IsValid, "The default preview options are valid" );
        Assert.False( new PrintPreviewOptions
        {
            MaximumZoomDpi = options.PreviewDpi - 1
        }.IsValid, "Zoom resolution cannot fall below preview resolution" );
        Assert.False( new PrintPreviewOptions
        {
            CachedPages = 0
        }.IsValid, "A preview must have space for at least one page" );
        using var preview = new PrintPreviewPanel( options );
        Assert.True( preview.Artifacts is null && preview.Message == PrintSetupText.PrintPreviewPreparing, "The preview starts without a document" );
    }

    // #443 and #700: settings are editable without a file picker or a font service, and two windows have separate histories.
    [ AvaloniaFact ]
    public void WindowHistoryAndRibbonUpdates()
    {
        LoadPrintStyles();
        PrintSettingsPanel panel = new( new NameScope(), new Favorites() );
        PrintSettingsPanel second = new( new NameScope(), new Favorites() );
        var initial = panel.Profile;
        var changed = PrintProfiles.Edit( initial, "gutter", PrintSettingValue.Of( 7.5m ) );
        panel.Change( changed, "Gutter" );
        Assert.False( second.UndoChange(), "The other window has no history" );
        Assert.True( panel.UndoChange() && panel.Profile == initial, "Undo restores the initial profile" );
        Assert.True( panel.RedoChange() && panel.Profile == changed, "Redo restores the edited profile" );
        // #700 and TD-78. Updating the print ribbon must not record a change. Typing twice in one field makes one undo step.
        PrintProfileEditor editor = new( second, _ =>
        {
        }, () =>
        {
        }, () =>
        {
        } );
        Dictionary<string, List<Control>> fields = new( StringComparer.Ordinal );
        PrintRibbonFields ribbon = new( () => editor, ( id, control ) => fields.Add( id, [ control ] ), ( _, _ ) => throw new InvalidOperationException() );
        var gutter = PrintRibbonCommands.Create().Single( command => command.Id == "print-gutter" );
        ribbon.Create( gutter );
        ribbon.Refresh( [ gutter ], fields );
        var number = ( NumericUpDown ) fields[ gutter.Id ].Single();
        var original = second.Profile;
        Assert.True( number.Value == second.StatusOf( "gutter" ).Effective.Value.Number
            && !second.UndoChange(), "Showing an inherited gutter leaves the inspector history empty" );
        number.Value = 7;
        number.Value = 8;
        Assert.True( second.StatusOf( "gutter" ).Effective.Value.Number == 8, "The inspector receives the last typed gutter" );
        Assert.True( second.UndoChange() && second.Profile == original && !second.UndoChange(), "One undo reverts both edits" );
    }

    // #700 and #446. A platform without a print engine may edit a profile, but must never pick a destination or render.
    [ AvaloniaFact ]
    public async Task UnavailableEngineAndSupersededImport()
    {
        LoadPrintStyles();
        PrintSettingsPanel second = new( new NameScope(), new Favorites() );
        PreviewHost unsupported = new( second );
        using var workspace = new PrintWorkspace( unsupported );
        // #442, #658 and #700. PrintSetup owns the bindings on both hosts. No inspector or native file picker is needed to query them.
        var bindings = PrintRibbonCommands.Create();
        var router = new CommandRegistry<PrintDeclaration>( () => null, () => [ .. bindings.Select( command => new PrintDeclaration( command.Id ) ) ] );
        workspace.RegisterCommands( router,
            bindings,
            () => throw new InvalidOperationException(),
            new PrintProfileStore( Path.Combine( Path.GetTempPath(), Path.GetRandomFileName(), PrintProfileStore.SettingsFileName ) ),
            ( _, _ ) => throw new InvalidOperationException(),
            () => throw new InvalidOperationException() );
        string[] profileActions = [ "print-profile", "print-profile-save", "print-profile-new", "print-profile-duplicate", "print-profile-export" ];
        Assert.True( profileActions.All( router.HasHandler ), "Every profile action is routed" );
        Assert.True( router.Unavailable( "print-gutter" ) is null, "Unrelated settings stay available without the desktop engine" );
        Assert.True( bindings.Where( command => command.Binding.Action == PrintRibbonAction.Output ).All( command => router.HasHandler( command.Id )
            && router.Unavailable( command.Id ) == PrintSetupText.PrintPreviewNeedsDesktop ),
            "All output commands explain the missing engine" );
        Assert.True( bindings.Where( command => command.Binding.Action is PrintRibbonAction.Rules or PrintRibbonAction.Review ).All( command => !router.HasHandler( command.Id ) ), "The separate preparation editors retain their commands" );
        workspace.QueuePrintPreview();
        Assert.True( workspace.PrintPreview.Message == PrintSetupText.PrintPreviewNeedsDesktop, "Preview explains a missing print engine" );
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.ExportPdf );
        Assert.True( unsupported.Status == PrintSetupText.PrintPreviewNeedsDesktop, "Export refuses a missing print engine before asking for a path" );
        // #658 and GuiSuite.PrintSettings. Changing a setting while the picker is open invalidates the pending file.
        unsupported.PickInput = () =>
        {
            second.Change( PrintProfiles.Edit( second.Profile, "gutter", PrintSettingValue.Of( 13m ) ), "Newer setting" );
            return Task.FromResult<string?>( "pending.bpprint" );
        };
        await workspace.ImportPrintProfileAsync();
        Assert.True( unsupported.Status == PrintSetupText.PrintOutputSourceChanged, "A superseded profile import stops before reading the file" );
        workspace.Cancel();
    }

    // #461 and #596 (99ffc418): a missing PDF blocks output and diagnostic export includes book text only on request.
    // Exercise the shared view directly, without a native window, a printer or a PDF renderer.
    [ AvaloniaFact ]
    public void DiagnosticExportRequiresConsent()
    {
        LoadPrintStyles();
        var initial = new PrintSettingsPanel( new NameScope(), new Favorites() ).Profile;
        var sheets = PrintImpositionPlan.Create( 0, 0, 0, new( PrintImpositionKind.Sequential, 0, PrintSheetDuplex.Off, 0, 0, 0, 0, 0, false ) );
        PrintArtifacts empty = new( [], [], 0, 0, 0, sheets, [], [] );
        var report = PrintPreflightReport.Create( empty, initial, PrintPreviewSurface.Pages );
        Assert.True( !report.CanWrite
            && report.Blocking.Contains( PrintSetupText.PrintPreviewNoPages, StringComparison.Ordinal ), "An empty print blocks output" );
        foreach ( var include in new[] { false, true }

        )
        {
            using var dialog = new PrintPreflightDialog( report );
            var consent = dialog.FindControl<CheckBox>( "PrintPreflightIncludeBookText" )!;
            Assert.False( consent.IsChecked, "Book text starts excluded" );
            if ( include )
            {
                consent.IsChecked = true;
            }

            object? answer = null;
            dialog.CloseRequested += result => answer = result;
            dialog.FindControl<Button>( "PrintPreflightSaveDiagnostics" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Assert.True( answer is PrintPreflightChoice { Action: PrintPreflightAction.SaveDiagnostics } choice
                && choice.IncludesBookText == include, "Only explicit consent includes book text" );
        }
    }

    private static bool HasCaptions( PrintSettingDefinition setting ) => PrintSettingText.Label( setting ).Length > 0
        && ( !setting.HasHelp
        || PrintSettingText.Help( setting ) is { Length: > 0 } )
        && ( setting.Choices.IsDefaultOrEmpty
        || setting.Choices.All( choice => PrintSettingText.Choice( setting, choice ).Length > 0 ) );
}

internal sealed record PrintDeclaration( string Id, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null ) : ICommandDeclaration;

internal sealed record Preferences( string SettingsPath ) : IWorkspacePreferences;

internal sealed class Favorites( params string[] ids ) : IPaperFavorites
{
    private readonly List<string> _formats = [ .. ids ];

    public IReadOnlyList<string> Ids => _formats;

    public bool Contains( string id ) => _formats.Contains( id );

    public void SetFavorite( string id, bool favorite )
    {
        _formats.Remove( id );
        if ( favorite )
        {
            _formats.Add( id );
        }
    }
}

internal sealed class Recents( params string[] ids ) : IPaperRecents
{
    public IReadOnlyList<string> Ids { get; private set; } = ids;

    public void Use( string id ) => Ids = [ id, .. Ids ];
}

internal sealed class PreviewHost( PrintSettingsPanel settings ) : IPrintWorkspaceHost
{
    public EditingSession Session { get; } = new();

    public PrintSettingsPanel Settings => settings;

    public PrintPreviewOptions Options { get; } = new();

    /// <summary>Whether the workspace that shows the preview is open, as the Print workspace is.</summary>
    public bool PreviewOffered { get; set; } = true;

    public Func<BookSnapshot, PrintArtifacts>? Render { get; set; }

    public Func<BookSnapshot, CancellationToken, Task<PrintArtifacts>>? RenderAsyncOverride { get; set; }

    public bool IsSupported => Render is not null || RenderAsyncOverride is not null;

    public bool Closed => false;

    public string? Status { get; private set; }

    public string? RevisionUnavailable() => null;

    public void ViewChanged()
    {
    }

    public void Report( string message ) => Status = message;

    public Task<PrintArtifacts> RenderAsync( BookSnapshot snapshot, PrintProfile profile, CancellationToken cancellationToken ) => RenderAsyncOverride?.Invoke( snapshot, cancellationToken ) ?? Task.FromResult( Render!( snapshot ) );

    /// <summary>Answers for a part of a print (#418).</summary>
    public Func<PrintOutputPart, Task<ImmutableArray<byte>>>? Take { get; init; }

    public Task<ImmutableArray<byte>> TakeAsync( PrintArtifacts print, PrintOutputPart part, CancellationToken cancellationToken ) =>
        Take?.Invoke( part ) ?? throw new NotSupportedException();

    /// <summary>The printers of the platform and the answer of the print dialog (#418).</summary>
    public IPrinters Printers { get; set; } = new NoPrinters();

    public Func<PrintJobRequest, Task<PrintJobChoice?>>? ChoosePrinter { get; set; }

    public Task<PrintJobChoice?> ChoosePrinterAsync( PrintJobRequest request ) => ChoosePrinter?.Invoke( request ) ?? throw new NotSupportedException();

    /// <summary>The long works the status line showed, in order, with what cancels each, and how many it shows now (#418).</summary>
    public List<( PrintWork Work, Action Cancel )> Works { get; } = [];

    public int RunningWorks { get; private set; }

    public IDisposable BeginWork( PrintWork work, string label, Action cancel )
    {
        Works.Add( ( work, cancel ) );
        RunningWorks ++;
        return new Running( this );
    }

    private sealed class Running( PreviewHost host ) : IDisposable
    {
        public void Dispose() => host.RunningWorks --;
    }

    public Task<PrintPreflightChoice> ReviewAsync( PrintPreflightReport report ) => throw new NotSupportedException();

    public Func<PrintArtifacts, PrintChangesChoice?>? InspectChanges { get; set; }

    /// <summary>The blocks of the Revision the workspace asked to open, in order.</summary>
    public List<PrintPreparedBlock> OpenedSources { get; } = [];

    public Task<PrintChangesChoice?> InspectChangesAsync( PrintArtifacts print ) => Task.FromResult( InspectChanges!( print ) );

    public Task ShowPreviewAsync() => Task.CompletedTask;

    public void OpenSource( PrintPreparedBlock block ) => OpenedSources.Add( block );

    public Func<PaperCatalogRequest, Task<PaperChoice?>>? ChoosePaper { get; set; }

    public Task<PaperChoice?> ChoosePaperAsync( PaperCatalogRequest request ) => ChoosePaper?.Invoke( request ) ?? throw new NotSupportedException();

    public Func<Task<string?>>? PickInput { get; set; }

    public Task<string?> PickProfileInputAsync( PrintProfileInput input ) => PickInput?.Invoke() ?? throw new NotSupportedException();

    public Task<ImmutableArray<byte>> ReadProfileInputAsync( PrintProfileInput input, string path ) => throw new NotSupportedException();

    public Task<string?> SaveProfilePathAsync( string profileName ) => throw new NotSupportedException();

    public Task WriteProfileAsync( PrintProfile profile, string path ) => throw new NotSupportedException();

    public Func<Task<string?>>? PickOutput { get; init; }

    public Task<string?> SavePathAsync( PrintDestination destination ) => PickOutput?.Invoke() ?? throw new NotSupportedException();

    /// <summary>The PDFs an export wrote, in order.</summary>
    public List<ImmutableArray<byte>> Written { get; } = [];

    public Task WritePdfAsync( ImmutableArray<byte> pdf, string path )
    {
        Written.Add( pdf );
        return Task.CompletedTask;
    }

    public Task WriteReportAsync( string report, string path ) => throw new NotSupportedException();

    public Task WriteDiagnosticsAsync( byte[] diagnostics, string path ) => throw new NotSupportedException();
}
