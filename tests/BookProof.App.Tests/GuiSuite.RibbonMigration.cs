using System.Globalization;
using Avalonia.Automation;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.App.Shell.Ribbon;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void RibbonMigration()
    {
        RibbonRegistrations();
        CaptureRibbonSurfaces();
        // #617 and #647, narrow Automation capture after 0d04886b. The Serbian caption pushed the desktop
        // close button beyond 480 DIP. The selected tab must retain its full name and regain its width on resize.
        Test( "A localized Automation tab keeps the desktop close button on screen",
            () => WithInterfaceLanguageRestored( () =>
        {
            foreach ( var language in new[]
            {
                InterfaceLanguageSetting.SerbianLatinTag, InterfaceLanguageSetting.SerbianCyrillicTag
            } )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                var studio = OpenRevisionSource( AutomationSource );
                Execute( studio, "workspace-automation" );
                var active = ( TabItem ) studio.Ribbon.SelectedItem!;
                ResizeStudio( studio, 480 );
                Check( Equals( active.Header, UiText.RibbonAutomation ) && active.IsEffectivelyVisible );
                if ( App.DrawsWindowChrome )
                {
                    var close = studio.Ribbon.GetVisualDescendants().OfType<Button>().Single( button => AutomationProperties.GetName( button ) == UiText.WindowClose );
                    var right = close.TranslatePoint( default, studio )!.Value.X + close.Bounds.Width;
                    Check( close is { IsEffectivelyVisible: true, Bounds.Width: > 0 } && right <= studio.Bounds.Width,
                        $"Close extends to {right} at {studio.Bounds.Width} DIP in {language}" );
                    var caption = active.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Text == UiText.RibbonAutomation );
                    Check( ToolTip.GetTip( caption ) as string == UiText.RibbonAutomation );
                }
                SaveCapture( studio, $"automation-{language}.png" );
                ResizeStudio( studio, 1440 );
                Check( ReferenceEquals( active, studio.Ribbon.SelectedItem ) && double.IsPositiveInfinity( active.MaxWidth ) && Equals( active.Header, UiText.RibbonAutomation ) );
                studio.CloseTestSession();
            }
        } ) );

        // #647 and #617. At the desktop minimum the Automation header drew the save state under the picker
        // and the work row covered status segments from 03b27e89. Exercise the responsive layout from #573
        // (3022b5cc) in both directions without losing the active page or the save state.
        Test( "Automation keeps status messages separate from work and zoom in a narrow desktop window",
            () =>
        {
            var studio = OpenRevisionSource( AutomationSource );
            Execute( studio, "workspace-automation" );
            var processing = Find<TextBlock>( studio, "StudioLocalProcessing" );
            var save = Find<TextBlock>( studio, "StudioStatusSaveState" );
            var search = studio.Commands[ "search-everywhere" ].OfType<Button>().Single();
            foreach ( var width in new[]
            {
                1440, 1024, 800, 700, 600, 480, 1440
            } )
            {
                ResizeStudio( studio, width );
                Check( studio.Ribbon.SelectedItem is TabItem { Tag: StudioRibbonTab.Automation, IsVisible: true } );
                Check( save.IsEffectivelyVisible && save.Text == studio.SaveLabel.Text && search.IsEffectivelyVisible );
                Check( processing.IsEffectivelyVisible && studio.ZoomSlider.IsEffectivelyVisible && studio.ValidationStatus.IsEffectivelyVisible );
                var validation = Bounds( studio.ValidationStatus );
                var work = Bounds( processing );
                Check( validation.Right <= work.Left || validation.Bottom <= work.Top, $"Status messages overlap processing at {width} DIP" );
                Check( Bounds( studio.ZoomLabel ).Right <= studio.Bounds.Width, $"Zoom runs outside {width} DIP" );
                if ( width != 480 )
                    continue;

                Check( !studio.SaveLabel.IsEffectivelyVisible && work.Bottom <= Bounds( studio.ZoomSlider ).Top );
                SaveCapture( studio, "automation-compact.png" );
            }

            Check( studio.SaveLabel.IsEffectivelyVisible && Math.Abs( Bounds( save ).Center.Y - Bounds( processing ).Center.Y ) < 1 );
            return;

            Rect Bounds( Control control ) => new( control.TranslatePoint( default, studio )!.Value, control.Bounds.Size );
        } );

        Test( "Ribbon groups stay inside the fixed band from 480 to 1440 DIP",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var tab = SelectRibbonPage( studio, StudioRibbonTab.Home );
            var strip = ( RibbonStrip ) tab.Content!;
            foreach ( var width in new[]
            {
                1440, 1280, 1024, 800, 480
            } )
            {
                ResizeStudio( studio, width );
                Check( Math.Abs( studio.Ribbon.Bounds.Height - 108 ) < 1, $"Header and ribbon height at {width}: {studio.Ribbon.Bounds.Height}" );
                Check( strip.Children.All( group => group.Bounds.X >= 0 && group.Bounds.Right <= strip.Bounds.Width + 1 ), $"A ribbon group exceeds {width} DIP" );
                var clipboard = OpenRibbonGroup( tab, UiText.Clipboard );
                Check( clipboard.GetVisualDescendants().OfType<SplitButton>().Any( button => Equals( button.Tag, "paste" ) ) );
            }
        } );

        // #239 (6d1fe247) selects real source objects. #647 keeps the selected Source tab after earlier
        // contextual tabs appear and disappear, in the same order no matter which object was visited first.
        Test( "Real source selections expose only the matching contextual tabs",
            () =>
        {
            const string path = "book.xhtml";
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contexts</title></head><body>"
                + "<table><tr><td>Cell</td></tr></table><p><img alt='Picture' src='image.png'/><a href='#note'>Local link</a></p>"
                + "<aside id='note' role='doc-footnote'><p>Note content</p></aside><p>Plain paragraph</p></body></html>";
            var studio = OpenRevisionSource( source );
            var code = PlaceCodeCaret( studio, BookSide.Revision, path, "Cell", 1 );
            var openedSource = code.Text;
            Check( Has( StudioRibbonTab.Source ) && Has( StudioRibbonTab.Table ) );
            var sourceTab = SelectRibbonPage( studio, StudioRibbonTab.Source );
            foreach ( var ( marker, expected ) in new[]
            {
                ( "Picture", StudioRibbonTab.Image ), ( "Local link", StudioRibbonTab.Link ), ( "Note content", StudioRibbonTab.Footnote )
            } )
            {
                code.CaretOffset = code.Text.IndexOf( marker, StringComparison.Ordinal ) + 1;
                Dispatcher.UIThread.RunJobs();
                Check( Has( expected ) && !Has( StudioRibbonTab.Table ), marker );
                Check( ReferenceEquals( sourceTab, studio.Ribbon.SelectedItem ) );
                Check( studio.Ribbon.Items.IndexOf( RibbonTab( studio, expected ) ) < studio.Ribbon.Items.IndexOf( sourceTab ) );
            }
            code.CaretOffset = code.Text.IndexOf( "Plain paragraph", StringComparison.Ordinal ) + 1;
            Dispatcher.UIThread.RunJobs();
            Check( Has( StudioRibbonTab.Source ) && !Has( StudioRibbonTab.Footnote ) );
            Check( code.Text == openedSource );
            return;
            bool Has( StudioRibbonTab kind ) => studio.Ribbon.Items.OfType<TabItem>().Any( tab => Equals( tab.Tag, kind ) );
        } );

        Test( "Recent projects and source roles survive reopening and repeated opens move the actual path to the front",
            () =>
        {
            var settings = Path.Combine( TempDirectory, "recent-files.json" );
            var first = new RecentWorkspaceFiles( settings );
            var projectPath = Path.Combine( TempDirectory, "project.bp" );
            var sourcePath = Path.Combine( TempDirectory, "Original", "book.epub" );
            var revisionPath = Path.Combine( TempDirectory, "Revision", "book.epub" );
            first.Remember( RecentFileKind.Project, projectPath );
            first.Remember( RecentFileKind.Revision, revisionPath );
            first.Remember( RecentFileKind.Original, sourcePath );
            first.Remember( RecentFileKind.Revision, revisionPath );

            var reopened = new RecentWorkspaceFiles( settings ).Read();
            Check( reopened.Length == 3 );
            Check( reopened[ 0 ] == new RecentWorkspaceFile( RecentFileKind.Revision, revisionPath ) );
            Check( reopened.Contains( new RecentWorkspaceFile( RecentFileKind.Original, sourcePath ) ) );
            Check( reopened.Contains( new RecentWorkspaceFile( RecentFileKind.Project, projectPath ) ) );
        } );
    }

    private void RibbonRegistrations()
    {
        // #647 and #432. A feature supplies a workspace without writing the person's library or extending WorkspaceKind.
        Test( "An installed workspace template opens by exact ID without an import",
            () =>
        {
            CustomWorkspace template = new( "proof-desk", "Proof desk", WorkspaceKind.Edit, [ StudioRibbonTab.Proofing, StudioRibbonTab.View ],
                [], nameof( StudioRibbonTab.Proofing ), [], EditingArrangement.Editing, WorkspaceLayoutKind.Edit, null );
            var studio = OpenComposedStudio( services => services.AddSingleton( template ) );
            var kept = studio.KeptWorkspaceNames().ToArray();
            Check( !studio.HandlesCommand( "workspace-template:absent" ) );
            Execute( studio, "workspace-template:proof-desk" );
            Check( studio.Ribbon.SelectedItem is TabItem { Tag: StudioRibbonTab.Proofing, IsVisible: true } );
            Check( studio.KeptWorkspaceNames().SequenceEqual( kept ) );
        } );

        // #647 and #648. An optional module adds a complete pane without a Studio or Core slot.
        Test( "A contributed panel receives a window host and a routed toggle",
            () =>
        {
            const string pane = "module-glossary";
            var studio = OpenComposedStudio( services =>
                services.AddSingleton<PanelDefinition>( new PanelDefinition<PanelHost<INameScope, Button>, Control>( pane, () => "Glossary",
                    host => new( host.Command( "view-code", "Code", "edit" ) ) )
                {
                    DefaultRegion = ToolDockRegion.Right
                } ) );
            var dock = studio.ToolDock!;
            Check( dock.PaneIds.Contains( pane ) && studio.HandlesCommand( "toggle-panel:" + pane ) );
            var content = ( StackPanel ) ( ( ScrollViewer ) dock.ContentFor( pane ) ).Content!;
            Check( content.Children.Single() is Button );
            if ( !dock.IsHidden( pane ) )
            {
                Execute( studio, "tool:hide:" + pane );
            }
            Check( dock.IsHidden( pane ) );
            Execute( studio, "toggle-panel:" + pane );
            Check( !dock.IsHidden( pane ) && dock.IsSelected( pane ) );
        } );

        // #647 and #646: removing the Source tool leaves its Code command available on another panel.
        // The routed button must act on the current editor. Optional slots must not leave a live toggle.
        Test( "Panel registrations share the command router when a dock surface is omitted",
            () =>
        {
            var studio = OpenComposedStudio( services =>
            {
                var omitted = services.Where( entry => entry.ImplementationInstance is PanelDefinition { Id: "source" or "notes" or "issues" } ).ToArray();
                foreach ( var entry in omitted )
                {
                    services.Remove( entry );
                }
                services.AddSingleton( new PanelPlacement( "styles", "view-code", 5 ) );
                services.AddSingleton( new PanelPlacement( "styles", "missing-command", 1 ) );
            } );

            var dock = studio.ToolDock!;
            Check( !dock.PaneIds.Contains( "source" ) && !dock.PaneIds.Contains( "notes" ) && !dock.PaneIds.Contains( "issues" ) );
            Check( studio.CommandUnavailable( "panel-source" ) == UiText.PanelNotInstalled );
            // #632: a prefix alone is not a registration. Status, ribbon and aliases agree on missing panels.
            Check( !studio.HandlesCommand( "toggle-panel:unknown" ) );
            Check( studio.CommandUnavailable( "toggle-panel:source" ) == UiText.PanelNotInstalled );
            Check( studio.CommandUnavailable( "toggle-panel:issues" ) == UiText.PanelNotInstalled );
            Check( !Find<Button>( studio, "StudioStatusIssues" ).IsEnabled );
            Check( !CommandControls<Button>( studio, "toggle-panel:source", StudioRibbonTab.View ).Single().IsEnabled );
            Check( studio.CommandUnavailable( "show-notes" ) == UiText.PanelNotInstalled );
            Check( studio.CommandUnavailable( "layout-proofreading" ) == UiText.PanelNotInstalled );
            Check( !studio.Commands.ContainsKey( "missing-command" ) );
            Execute( studio, "view-design", "panel-styles" );
            var panel = ( StackPanel ) ( ( ScrollViewer ) dock.ContentFor( "styles" ) ).Content!;
            var buttons = panel.Children.OfType<Button>().ToArray();
            Check( buttons.Select( button => button.Tag ).Take( 4 ).SequenceEqual( [ "view-code", "new-style", "modify-style", "stylesheet" ] ) );
            Check( studio.State.Editor == EditorView.Design );
            buttons[ 0 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Settle( studio );
            Check( studio.State.Editor == EditorView.Code );
            Check( dock.IsSelected( "styles" ) );
        } );

        // #647: contributions from unrelated features have stable placement, can share a router target,
        // and do not require edits to the workspace that displays the tab.
        Test( "Ribbon registrations order additional groups and route through the current editor",
            () =>
        {
            var studio = OpenComposedStudio( services =>
            {
                services.AddRibbonGroup( StudioRibbonTab.References, "second", 15, () =>
                    new( ShellText.View, 1, new RibbonButton( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "fit-width", RibbonCommandSize.Small ) ) );
                services.AddRibbonGroup( StudioRibbonTab.References, "first", 15, () =>
                    new( UiText.Workspace, 1, new RibbonButton( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "fit-width", RibbonCommandSize.Large ) ) );
            } );
            var tab = SelectRibbonPage( studio, StudioRibbonTab.References );
            var strip = ( RibbonStrip ) tab.Content!;
            var labels = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName ).Take( 4 );
            Check( labels.SequenceEqual( [ NavigationText.RibbonNotes, UiText.Workspace, ShellText.View, UiText.RibbonCitations ] ) );
            // The portable declaration has no control references. Exercise the button rendered in its actual group.
            var content = OpenRibbonGroup( tab, UiText.Workspace );
            var action = content.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Tag, "maximize-editor" ) );
            Check( studio.Commands[ "maximize-editor" ].Contains( action ) );
            Check( !studio.EditorMaximized );
            action.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( studio.EditorMaximized );
            Execute( studio, "maximize-editor" );
            Check( !studio.EditorMaximized );
        } );

        // #647 and #442. Print groups from 5d4d26fc used to precede all registered
        // extensions. An inserted group must respect placement and keep the inspector on Typography.
        Test( "Ribbon registrations can extend the middle of the Print grid without stealing its inspector",
            () =>
        {
            const StudioRibbonTab tab = StudioRibbonTab.Typesetting;
            var studio = OpenComposedStudio( services => services.AddRibbonGroup( tab, "styles", 15, () =>
                new( UiText.Workspace, 1, new RibbonButton( "panel-styles", ShellText.View, "panels", RibbonCommandSize.Small ) ) ) );
            Execute( studio, "workspace-print" );
            var strip = ( RibbonStrip ) SelectRibbonPage( studio, tab ).Content!;
            Settle( studio );
            var groups = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName );
            Check( groups.Take( 3 ).SequenceEqual( [ UiText.PrintGroupFonts, UiText.Workspace, UiText.PrintGroupAlignment ] ) );
            Check( studio.PrintSettings.ShownCategory == PrintSettingCategory.Fonts );
        } );

        // #647 and #470 (e271000b, 9ee6e251). Structure offers both pages. The same extension
        // must fit between their built-in groups without replacing either validation command.
        Test( "Structure accepts one ordered contribution on EPUB and Validation",
            () => CheckOrderedGroups( "workspace-structure",
                ( StudioRibbonTab.Epub, [ UiText.Source, NavigationText.RibbonNotes, SourceEditingText.RibbonDrafts, UiText.Structure, UiText.RibbonPackage, ControlsText.Validation ] ),
                ( StudioRibbonTab.Validation, [ UiText.RibbonChecks, NavigationText.RibbonNotes, UiText.RibbonFindings, UiText.RibbonValidationProfiles ] ) ) );

        // #647 and #239 (8891740c, 7aa8e154). Review must accept the same placement
        // on Proofing and View while keeping the dictionaries and panels in their original order.
        Test( "Review accepts one ordered contribution on Proofing and View",
            () => CheckOrderedGroups( "workspace-review",
                ( StudioRibbonTab.Proofing, [ UiText.Proofing, NavigationText.RibbonNotes, UiText.RibbonChecks, ControlsText.Language, ProofingText.RibbonDictionaries, UiText.RibbonTextCleanup, ProofingText.RibbonIssues ] ),
                ( StudioRibbonTab.View, [ ShellText.Document, NavigationText.RibbonNotes, ShellText.Appearance, ShellText.RibbonDisplay, ShellText.Panels ] ) ) );

        // #647 and #355 (d61c4aa8). A feature placed between Font and Paragraph
        // used to be appended after every Home group, regardless of its order.
        Test( "Edit accepts a contributed Home group between Font and Paragraph",
            () =>
        {
            var studio = OpenComposedStudio( services =>
            {
                services.AddRibbonGroup( StudioRibbonTab.Home, "proof", 25,
                    () => new( ControlsText.Preview, 2, new RibbonButton( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "fit-width", RibbonCommandSize.Icon ) ) );
            } );
            var home = SelectRibbonPage( studio, StudioRibbonTab.Home );
            var groups = ( ( RibbonStrip ) home.Content! ).Children.OfType<RibbonGroup>();
            Check( groups.Select( AutomationProperties.GetName ).SequenceEqual(
                [ UiText.Clipboard, DocumentSurfacesText.Font, ControlsText.Preview, ControlsText.Paragraph, UiText.Structure, UiText.RibbonActiveStyle, ProofingText.TypographyGroup ] ) );
            var preview = OpenRibbonGroup( home, ControlsText.Preview );
            var button = preview.GetVisualDescendants().OfType<Button>().Single( control => Equals( control.Tag, "maximize-editor" ) );
            Check( studio.Commands[ "maximize-editor" ].Contains( button ) );
            studio.CloseTestSession();
        } );

        // #647 and #239. Before the migration, all six Compare groups from 8891740c were
        // inserted before every extension, even one ordered between Sources and Comparison.
        Test( "Compare accepts a feature group between its source selector and comparison options",
            () =>
        {
            var studio = OpenComposedStudio( services => services.AddRibbonGroup( StudioRibbonTab.Compare, "search", 15, () =>
                new( ShellText.FindInEPUB, 1, new RibbonButton( "focus-find", ShellText.FindInEPUB, "search", RibbonCommandSize.Small ) ) ) );
            Execute( studio, "mode-compare" );
            var page = SelectRibbonPage( studio, StudioRibbonTab.Compare );
            var strip = ( RibbonStrip ) page.Content!;
            var captions = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName );
            Check( captions.SequenceEqual( [ UiText.Sources, ShellText.FindInEPUB, UiText.Comparison, UiText.UniformTypographyGroup, ControlsText.Changes, ControlsText.Review, UiText.RibbonBatch ] ) );
            var search = OpenRibbonGroup( page, ShellText.FindInEPUB ).GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Tag, "focus-find" ) );
            Check( studio.Commands[ "focus-find" ].Contains( search ) );
        } );

        // #647/#412: restoring a built-in layout without its preferred tab must leave a usable
        // View tab. A missing presentation does not remove the feature's independent commands.
        Test( "Ribbon registrations fall back to View without the preferred page",
            () =>
        {
            var studio = WithoutPage( StudioRibbonTab.Automation );
            Execute( studio, "workspace-automation" );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.Automation );
            Check( studio.Ribbon.Items.OfType<TabItem>().All( item => !Equals( item.Tag, StudioRibbonTab.Automation ) ) );
            Check( studio.Ribbon.SelectedItem is TabItem { Tag: StudioRibbonTab.View, IsVisible: true } );
            Check( studio.CommandUnavailable( "automation-dry-run" ) == UiText.AutomationPlanEmpty );
            Execute( studio, "workspace-edit" );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.Edit );
        } );

        // #647 and #432 (7aa8e154). The saved layout has no View fallback. An edition without
        // EPUB used to leave its old hidden Home tab selected even with two installed alternatives.
        Test( "A custom workspace without its first page opens the next installed page in saved order",
            () =>
        {
            var studio = WithoutPage( StudioRibbonTab.Epub );
            var file = Path.Combine( TempDirectory, "missing-page.bpworkspace" );
            CustomWorkspace desk = new( "missing-page",
                "Proof desk",
                WorkspaceKind.Edit,
                [ StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.Insert ],
                [],
                nameof( StudioRibbonTab.Epub ),
                [],
                EditingArrangement.Editing,
                WorkspaceLayoutKind.Edit,
                null );
            File.WriteAllText( file, CustomWorkspaceFile.Serialize( desk ) );
            studio.Files.Pick = ( _, patterns ) =>
            {
                Check( patterns.Contains( FilePatterns.WorkspacePattern ) );
                return Task.FromResult<string?>( file );
            };
            Execute( studio, "workspace-import", "workspace-custom:missing-page" );
            Check( studio.Ribbon.SelectedItem is TabItem { Tag: StudioRibbonTab.Proofing, IsVisible: true } );
            var exported = Path.Combine( TempDirectory, "missing-page-export.bpworkspace" );
            ExportTo( studio, "workspace-export", exported );
            var saved = CustomWorkspaceFile.Parse( File.ReadAllText( exported ), _ => true ).Workspace;
            Check( saved.InitialTab == desk.InitialTab && saved.Tabs.SequenceEqual( desk.Tabs ) );
        } );

        // #647 and the V8.2 application menu (2ff77b26): localized captions are not identities.
        // An extra section with the same heading cannot duplicate Settings or bypass command routing.
        Test( "Application menu registrations preserve one Settings menu when two captions match",
            () =>
        {
            var studio = OpenComposedStudio( services =>
            {
                services.AddSingleton( new ApplicationMenuSection( "additional", 5, () => ShellText.MenuApplication ) );
                services.AddSingleton( new MenuPlacement( "additional", "maximize-editor", 10, () => DocumentSurfacesText.MaximizeEditor ) );
                services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "theme-graphite", 15, () => ShellText.Graphite ) );
            } );
            Execute( studio, "application-menu" );
            Dispatcher.UIThread.RunJobs();
            var settings = studio.Commands[ "settings" ].OfType<Button>().Single();
            var choices = settings.ContextMenu!.Items.OfType<MenuItem>().ToArray();
            Check( studio.Commands[ "theme-graphite" ].Contains( choices[ 1 ] ) );
            Check( Equals( choices[ 1 ].Header, ShellText.Graphite ) );
            var action = ( ( StackPanel ) settings.Parent! ).Children.OfType<Button>().First();
            Check( Equals( action.Tag, "maximize-editor" ) && !studio.EditorMaximized );
            action.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( studio.EditorMaximized );
        } );

        // #667 and #647 (bf8cd0d6, 94b02abd). Ribbon tests own registration and empty-tab rules.
        // Studio must format the original five failures with the offending tab in the active UI language (#477).
        Test( "Ribbon registrations identify the conflicting tab in each interface language",
            () => WithInterfaceLanguageRestored( () =>
        {
            ContextRibbonTab table = new( StudioRibbonTab.Table, 10, () => UiText.Table );
            RibbonSection section = new( table.Tab, "editing", 10, () => throw new InvalidOperationException() );
            foreach ( var language in new[]
            {
                InterfaceLanguageSetting.EnglishTag, InterfaceLanguageSetting.SerbianLatinTag, InterfaceLanguageSetting.SerbianCyrillicTag
            } )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                Refused( [ table, table ], [ section ], table.Tab );
                Refused( [ table ], [ section, section with
                {
                    Order = 20
                } ], table.Tab );
                Refused( [ table ], [ section with
                {
                    Id = " "
                } ], table.Tab );
                Refused( [ table ], [ section with
                {
                    Tab = StudioRibbonTab.File
                } ], StudioRibbonTab.File );
                Refused( [ table with
                {
                    Tab = StudioRibbonTab.Home
                } ], [], StudioRibbonTab.Home );
            }
            return;

            void Refused( ContextRibbonTab[] tabs, RibbonSection[] sections, StudioRibbonTab invalid )
            {
                try
                {
                    _ = RibbonHost.Catalog.Compose( tabs, sections );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == UiText.Format( UiText.InvalidRibbonRegistration, invalid ) );
                    return;
                }
                Check( false );
            }
        } ) );

        return;

        void CheckOrderedGroups( string workspace, params ( StudioRibbonTab Page, string[] Headers )[] pages )
        {
            var studio = OpenComposedStudio( services =>
            {
                foreach ( var ( page, _ ) in pages )
                {
                    services.AddRibbonGroup( page, "notes", 15,
                        () => new( NavigationText.RibbonNotes, 1, new RibbonButton( "show-notes", NavigationText.RibbonShowNotes, "list", RibbonCommandSize.Small ) ) );
                }
            } );
            Execute( studio, workspace );
            foreach ( var ( page, expected ) in pages )
            {
                var strip = ( RibbonStrip ) SelectRibbonPage( studio, page ).Content!;
                var names = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName );
                Check( names.SequenceEqual( expected ) );
            }
        }

        // #647, 9a429d0c. Omit just the header and retain every group and command.
        StudioWindow WithoutPage( StudioRibbonTab page ) => OpenComposedStudio( services =>
        {
            var ( registration, ribbon ) = services
                .Select( entry => ( Entry: entry, Ribbon: ( entry.ImplementationInstance as WorkspaceRibbonFactory )?.Invoke( UiText.Lookup ) ) )
                .Single( item => item.Ribbon?.Page.Tab == page );
            services.Remove( registration );
            foreach ( var section in ribbon!.Sections )
            {
                services.AddSingleton( section );
            }
        } );
    }
}
