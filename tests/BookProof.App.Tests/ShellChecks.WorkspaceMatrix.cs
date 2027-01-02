using Avalonia.Controls.Primitives;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

// Issue #471 ("V17 new groups and panels at width/scale/theme/locale ..., verify no overlap and no hidden-target mutations"; "Exercise session
// transitions"; "Reading/Print independent state and output-only invariants"; screenshot fixtures): the twelve built-in workspaces together. The
// checks of each workspace's own issue open one workspace, mostly in English; a control that fits there can be cut off in the next or in Cyrillic.
public sealed partial class ShellChecks
{
    private static readonly double[] WorkspaceWidths = [ 480, 800, 1040, 1440, 1920 ];
    // #763. Windows offers 125% first on many notebooks. Each language starts with another scale, so every workspace is drawn at all four of them.
    private static readonly double[] WorkspaceScales = [ 1, 1.25, 1.5, 2 ];

    // #709. Chapter operations in the compact Structure ribbon must remain reachable without opening the file menu.
    [ AvaloniaFact( DisplayName = "Structure groups chapter changes beside navigation and file references" ) ]
    public void StructureChapterTools() => CheckWorkspaceRibbon( OpenRevision( NavigationBook() ),
        "workspace-structure",
        StudioRibbonTab.Structure,
        [ StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ "toc", "file-add-document", "insert-section-break", "file-merge-next", "file-rename", "file-remove", "file-references" ] );

    // #709. V18 task order must survive round trips without replacing the installed pages.
    [ AvaloniaFact( DisplayName = "Built-in task tabs follow the workspace order and restore the same Edit pages" ) ]
    public void WorkspaceOrderRoundTrip()
    {
        var studio = OpenDemoDesign();
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-edit" );
        var original = Installed().ToArray();
        Assert.Equal( [ StudioRibbonTab.Home, StudioRibbonTab.Format, StudioRibbonTab.Insert, StudioRibbonTab.Styles, StudioRibbonTab.Design ], ShownRibbonTabs( studio ).Take( 5 ) );
        Execute( studio, "workspace-references" );
        Assert.Equal<StudioRibbonTab>( [ StudioRibbonTab.Home, StudioRibbonTab.References, StudioRibbonTab.Insert, StudioRibbonTab.View ], ShownRibbonTabs( studio ) );
        Execute( studio, "workspace-accessibility" );
        Assert.True( ShownRibbonTabs( studio ).SequenceEqual( [ StudioRibbonTab.Home, StudioRibbonTab.Validation, StudioRibbonTab.Structure, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ] ) );
        Execute( studio, "workspace-edit" );
        Assert.True( Installed().SequenceEqual( original ) );
        return;

        IEnumerable<TabItem> Installed() => studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.Tag is StudioRibbonTab page && !RibbonContext.Supports( page ) );
    }

    [ AvaloniaTheory( DisplayName = "Every ribbon of all twelve workspaces shows its controls whole, named and apart at every width, and the walk keeps the books and both drafts" ) ]
    [ InlineData( null, 0 ) ]
    [ InlineData( "interface-language-serbian", 1 ) ]
    [ InlineData( "interface-language-serbian-cyrillic", 2 ) ]
    [ InlineData( "Modern Hebrew", 3 ) ]
    public void EveryWorkspaceFitsAtEveryWidth( string? language, int firstScale ) => WithInterfaceLanguageRestored( () =>
    {
        const string first = "<h1>Glava</h1><p>Prvi pasus.</p>", second = "<h1 id='target-heading'>Druga</h1><p>Drugi pasus.</p>";
        var studio = OpenBooks( TwoChapterBook( first, second ), TwoChapterBook( first, second ) );
        if ( language is not null )
        {
            studio = language.StartsWith( "interface-", StringComparison.Ordinal ) ? HandOver( studio, language ) : ChooseLanguage( studio, language );
        }
        var session = studio.Session;
        var valid = session.Open( BookSide.Revision, "book.xhtml" );
        var invalid = session.Open( BookSide.Revision, "second.xhtml" );
        session.UpdateDraft( valid, valid.Draft.Replace( "</body>", "<p>Nacrt.</p></body>", StringComparison.Ordinal ) );
        session.UpdateDraft( invalid, invalid.Draft.Replace( "</body>", "<p></body>", StringComparison.Ordinal ) );
        var ( original, revision ) = SnapshotBooks( studio );
        var ( kept, broken, history ) = ( valid.Draft, invalid.Draft, session.HistoryCount );
        var faults = new List<string>();
        var themes = StudioThemes.Choices.Where( choice => choice.Preference != AppearancePreference.System ).Select( choice => choice.Command ).ToArray();

        // #709. Snapshot the original height before testing the three V18 windows so the next workspace keeps the same five legacy sizes.
        ( double Width, double Height )[] sizes = [ .. WorkspaceWidths.Select( width => ( width, studio.Height ) ), ( 900, 690 ), ( 1280, 800 ), ( 1680, 960 ) ];
        foreach ( var ( index, kind ) in Enum.GetValues<WorkspaceKind>().Index() )
        {
            // The themes take turns, and so do the scales of the screen, which round every width differently.
            studio.SetRenderScaling( WorkspaceScales[ ( index + firstScale ) % WorkspaceScales.Length ] );
            Execute( studio, themes[ index % themes.Length ], WorkspaceCommand( kind ) );
            Assert.True( studio.State.ActiveWorkspace == kind, $"{kind} did not open: {studio.GlobalStatus.Text}" );
            foreach ( var ( width, height ) in sizes )
            {
                studio.Height = height;
                var visited = false;
                foreach ( var tab in ShowEachRibbonTab( studio, width ) )
                {
                    visited = true;
                    faults.AddRange( GuiCaptureReport.Faults( studio )
                        .Select( fault => $"{kind}, {tab} at {width} × {height}: {fault}" ) );
                }
                Assert.True( visited, $"{kind} has no visible ribbon tabs at {width} × {height}" );
            }

            Assert.True( Preserved( session.Project.Before!, original ) && Preserved( session.Project.After!, revision ) && valid.Draft == kept && invalid.Draft == broken && session.HistoryCount == history,
                $"Showing the ribbons of {kind} changed a book, a draft or the history" );
        }

        // One control that does not fit is cut off on every ribbon, so the message names each control once.
        var controls = faults.GroupBy( fault => fault[ ( fault.IndexOf( ": ", StringComparison.Ordinal ) + 2 ) .. ].Split( " [" )[ 0 ] )
            .Select( group => $"{group.Count()} × {group.First()}" );
        Assert.True( faults.Count == 0, $"{faults.Count} faults: " + string.Join( "; ", controls ) );
        studio.CloseTestSession();
    } );

    // Issue #471: the matrix above found these at the smallest window. Tabs that did not fit wrapped into a row the strip does not show, and the
    // actions of the Correction pane left its two texts no width at all, which no control report calls a fault.
    [ AvaloniaFact( DisplayName = "In the smallest window every document tab can be reached and both texts of a correction can be read" ) ]
    public void TheSmallestWindowKeepsTabsAndCorrection()
    {
        const string first = "<h1>First</h1><p>One.</p>", second = "<h1 id='target-heading'>Second</h1><p>Two.</p>";
        var studio = OpenBooks( TwoChapterBook( first, second ), TwoChapterBook( first, second ) );
        Execute( studio, "workspace-compare" );
        ResizeStudio( studio, WorkspaceWidths[ 0 ] );
        Settle( studio );
        Assert.All( [ "StudioBeforeChange", "StudioAfterChange" ], name => Assert.InRange( Find<TextBox>( studio, name ).Bounds.Width, 150, WorkspaceWidths[ 0 ] ) );
        // #675: the last action wraps below the editors in a narrow dock and must remain reachable.
        var pane = Find<TabItem>( studio, "StudioCorrectionTab" );
        var reviewed = studio.Commands[ "reviewed" ].OfType<Button>().Single( button => button.GetVisualAncestors().Any( ancestor => ReferenceEquals( ancestor, pane.Content ) ) );
        reviewed.BringIntoView();
        Settle( studio );
        Assert.True( reviewed.Bounds.Height > 0 && LayoutValue.Unchanged( ShownBounds( studio, reviewed ).Height, reviewed.Bounds.Height ) );

        Execute( studio, "workspace-review" );
        ResizeStudio( studio, WorkspaceWidths[ 0 ] );
        Settle( studio );
        // #411, #418 and #471. Review follows the active book. Edit retains the scrollable chapter strip.
        var bookTab = Assert.Single( studio.DocumentTabs.Items.OfType<TabItem>() );
        Assert.Equal( studio.State.ActiveSide, Assert.IsType<BookSide>( bookTab.Tag ) );
        Assert.True( bookTab.IsSelected && Shown( bookTab ) );

        Execute( studio, "workspace-edit" );
        ResizeStudio( studio, WorkspaceWidths[ 0 ] );
        Settle( studio );
        var tabs = studio.DocumentTabs.Items.OfType<TabItem>().ToArray();
        Assert.Equal( 2, tabs.Length );
        studio.DocumentTabs.SelectedIndex = 1;
        Settle( studio );
        Assert.True( Shown( tabs[ 1 ] ), "The tab of the chosen document is not in view" );

        // #675, Checks 2783. Edit can fit both chapter tabs at 480 DIP. Exercise overflow explicitly
        // with room for either tab, then switch while the last chapter is outside the viewport.
        studio.DocumentTabs.MaxWidth = Math.Ceiling( tabs.Max( tab => tab.Bounds.Width ) ) + 16;
        studio.DocumentTabs.SelectedIndex = 0;
        Settle( studio );
        Assert.True( Shown( tabs[ 0 ] ) );
        Assert.False( Shown( tabs[ 1 ] ) );
        studio.DocumentTabs.SelectedIndex = 1;
        Settle( studio );
        Assert.True( Shown( tabs[ 1 ] ) );
        Assert.False( Shown( tabs[ 0 ] ) );

        // The wheel over the strip brings the other tab in, and it stays although it is not the chosen one.
        studio.MouseWheel( tabs[ 1 ].TranslatePoint( new( tabs[ 1 ].Bounds.Width / 2, 10 ), studio )!.Value, new( 0, 5 ) );
        Settle( studio );
        Assert.True( Shown( tabs[ 0 ] ) && studio.DocumentTabs.SelectedIndex == 1, "The wheel did not bring the first tab in" );
        studio.CloseTestSession();
        return;

        bool Shown( TabItem tab ) => tab.Bounds.Width > 0 && LayoutValue.Unchanged( ShownBounds( studio, tab ).Width, tab.Bounds.Width );
    }

    // Issue #471 ("Reading/Print independent state and output-only invariants"). The print setting has to show in the output: a heading keeps
    // with the paragraph after it in columns too, so a chapter of those two alone prints the same in one and in two columns. The second
    // paragraph is what the second column holds.
    [ AvaloniaFact( DisplayName = "Reading settings and print settings do not reach each other, and neither reaches the exported book" ) ]
    public void ReadingAndPrintStateAreIndependent()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Knjiga</title></head><body><h1>Glava</h1><p>Prvi pasus.</p><p>Drugi pasus.</p></body></html>" );
        var committed = Snapshot( studio.Session.Project.After! );
        var ( exported, printed ) = ( Exported( "before.epub" ), Printed( "before.pdf" ) );

        Execute( studio, "workspace-reading" );
        ResizeStudio( studio, 1440 );
        Find<ComboBox>( studio, "ReadingFontField" ).SelectedIndex = 1;
        Find<NumericUpDown>( studio, "ReadingScaleField" ).Value = 150;
        Execute( studio, "reading-justify", "paper-theme" );
        Dispatcher.UIThread.RunJobs();
        var reading = studio.Reading;
        Assert.True( reading is { Font: ReadingFont.Serif, Scale: 1.5 }, "The reading fields did not set the reading preferences: " + reading );
        Assert.True( Printed( "reading.pdf" ).SequenceEqual( printed ), "A reading setting changed the print" );

        Execute( studio, "workspace-print" );
        studio.PrintSettings.Change( PrintProfiles.Edit( studio.PrintSettings.Profile, "columns", PrintSettingValue.Of( 2m ) ), "columns" );
        Dispatcher.UIThread.RunJobs();
        Assert.False( Printed( "columns.pdf" ).SequenceEqual( printed ), "The print setting did not reach the print" );
        Execute( studio, "workspace-reading" );
        Assert.True( studio.Reading == reading && Find<NumericUpDown>( studio, "ReadingScaleField" ).Value == 150, "A print setting changed the reading preferences" );
        Assert.True( PrintProfiles.Value( studio.PrintSettings.Profile, "columns" ).Number == 2m, "Returning to Reading lost the print setting" );

        Assert.True( Preserved( studio.Session.Project.After!, committed ) && Exported( "after.epub" ).All( resource => exported[ resource.Key ].SequenceEqual( resource.Value ) ),
            "Reading or print settings are part of the exported book" );
        studio.CloseTestSession();
        return;

        Dictionary<string, byte[]> Exported( string name )
        {
            var path = Path.Combine( TempDirectory, name );
            Pump( studio.ExportRevisionToAsync( path ) );
            return Snapshot( Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult() );
        }

        byte[] Printed( string name )
        {
            var path = Path.Combine( TempDirectory, name );
            Pump( studio.ExportPrintPdfToAsync( path ) );
            return File.ReadAllBytes( path );
        }
    }

    /// <summary>Each built-in workspace as it opens, for a person to compare with the V17 reference: at the normal width in every theme and narrow in the light one.</summary>
    internal void CaptureWorkspaces( GuiCaptureReport report )
    {
        var studio = OpenDemoDesign();
        foreach ( var ( theme, preference ) in ShowEachCaptureTheme( studio ) )
        {
            foreach ( var ( size, width ) in CaptureWidths.Where( item => item.Name == "normal" || item.Name == "narrow" && preference == AppearancePreference.Light ) )
            {
                foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
                {
                    Execute( studio, WorkspaceCommand( kind ) );
                    ResizeStudio( studio, width );
                    SettlePrintPreview( studio );
                    studio.UpdateLayout();
                    report.Add( studio, $"workspace-{kind.ToString().ToLowerInvariant()}-{theme}-{size}", "workspace", theme );
                }
            }
        }

        studio.CloseTestSession();
    }

    // #745. The Book popup and the status actions must remain usable at both desktop densities, including Reading.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Book, Edit, Reading and Print keep reachable status controls at both desktop densities and window sizes" ) ]
    public void WorkspaceDesktopDensity() => CheckDesktopDensity( null, WorkspaceKind.Edit, WorkspaceKind.Reading, WorkspaceKind.Print );

    // #709. In Checks 2783 the default slider occupies 50 DIP in a status row with a 26 DIP minimum.
    // Run 2796 gained 24 DIP but clipped the thumb. Compare the Fluent defaults to the live status theme in the same window.
    internal void CaptureDesktopDensity( GuiCaptureReport report ) => CheckDesktopDensity( report, WorkspaceKind.Edit, WorkspaceKind.Print );

    private void CheckDesktopDensity( GuiCaptureReport? report, params WorkspaceKind[] kinds )
    {
        var studio = OpenDemoDesign();
        Execute( studio, "theme-light" );
        var zoom = Find<Slider>( studio, "StudioZoom" );
        var editor = Find<ContentControl>( studio, "StudioEditorContent" );
        var revision = Snapshot( studio.Session.Project.After! );
        foreach ( var kind in kinds )
        {
            Execute( studio, WorkspaceCommand( kind ) );
            Assert.Equal( kind, studio.State.ActiveWorkspace );
            foreach ( var ( width, height ) in new[] { ( 1280, 800 ), ( 900, 690 ) } )
            {
                studio.Height = height;
                ResizeStudio( studio, width );
                var name = $"density-{kind.ToString().ToLowerInvariant()}-{width}x{height}-";
                var resources = zoom.Resources.ToArray();
                zoom.Resources.Clear();
                var before = Capture( name + "default" );
                var value = zoom.Value;
                foreach ( var ( key, resource ) in resources )
                {
                    zoom.Resources.Add( key, resource );
                }

                var compact = Capture( name + "compact" );
                Assert.True( compact > before );
                var expected = kind == WorkspaceKind.Print ? ( double ) studio.PrintPreview.ShownPercent : value;
                Assert.Equal( expected, zoom.Value, 5 );
                Assert.True( zoom.Bounds.Height >= StudioLayout.Number( "Target.Minimum", studio ) );
                var thumb = zoom.GetVisualDescendants().OfType<Thumb>().Single();
                var top = thumb.TranslatePoint( default, zoom )!.Value.Y;
                Assert.InRange( top, 0d, zoom.Bounds.Height - thumb.Bounds.Height );
            }
        }

        Assert.True( Preserved( studio.Session.Project.After!, revision ) );
        studio.CloseTestSession();
        return;

        double Capture( string name )
        {
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            SettlePrintPreview( studio );
            if ( report is null )
            {
                SaveCapture( studio, $"win19-745-{name}.png" );
                CheckDensityControls( studio, zoom );
            }
            else
            {
                report.Add( studio, name, "workspace", "light" );
            }
            return editor.Bounds.Height;
        }
    }

    private static void CheckDensityControls( StudioWindow studio, Slider zoom )
    {
        var ( save, recent ) = OpenBookMenu( studio );
        Assert.True( save.IsEffectivelyVisible && save.Bounds.Height >= StudioLayout.Number( "Target.Minimum", studio ) );
        Assert.True( recent.IsEffectivelyVisible && recent.Bounds.Width > 0 );
        KeyStroke( TopLevel.GetTopLevel( save )!, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Settle( studio );
        Assert.True( zoom is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } );
        Assert.True( ShownBounds( studio, zoom ).Height >= StudioLayout.Number( "Target.Minimum", studio ) );

        if ( studio.State.ActiveWorkspace != WorkspaceKind.Edit )
            return;

        var issues = Find<Button>( studio, "StudioStatusIssues" );
        var dock = studio.ToolDock!;
        Assert.True( issues.IsEffectivelyEnabled && ShownBounds( studio, issues ).Width > 0 );
        var hidden = dock.IsHidden( "issues" );
        ToggleIssues();
        Assert.NotEqual( hidden, dock.IsHidden( "issues" ) );
        ToggleIssues();
        Assert.Equal( hidden, dock.IsHidden( "issues" ) );
        return;

        void ToggleIssues()
        {
            issues.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            PumpCommand( studio );
            Settle( studio );
        }
    }

    private static string WorkspaceCommand( WorkspaceKind kind ) => "workspace-" + kind.ToString().ToLowerInvariant();

    /// <summary>The part of a control that its clipping ancestors leave on the screen.</summary>
    private static Rect ShownBounds( StudioWindow studio, Control control )
    {
        return control.GetVisualAncestors()
            .OfType<Control>()
            .Where( ancestor => ancestor.ClipToBounds )
            .Aggregate( Placed( control ), ( bounds, clip ) => bounds.Intersect( Placed( clip ) ) );

        Rect Placed( Control shown ) => shown.TransformToVisual( studio ) is { } place ? new Rect( shown.Bounds.Size ).TransformToAABB( place ) : default;
    }
}
