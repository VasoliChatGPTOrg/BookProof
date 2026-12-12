using Avalonia.Automation;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.App.Shell.Ribbon;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void RibbonMigration()
    {
        RibbonRegistrations();
        CaptureRibbonSurfaces();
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

        Test( "Reading settings survive reopening independently of the document presentation",
            () =>
        {
            var path = Path.Combine( TempDirectory, "reading.json" );
            var settings = new ReadingPreferenceStore( path );
            var preferences = new ReadingPreferences( ReadingScheme.Sepia, ReadingFont.Serif, 1.5, 1.8, 760, 42 );
            settings.Choose( preferences );
            Check( new ReadingPreferenceStore( path ).Current == preferences );
            var original = new DocumentPresentation
            {
                Width = 980,
                Font = ReadingFont.Book
            };
            var display = preferences.ApplyTo( original );
            Check( display is { Width: 760, Font: ReadingFont.Serif, Left: 42 } );
            Check( original is { Width: 980, Font: ReadingFont.Book } );
            settings.Choose( new() );
            Check( settings.Current == new ReadingPreferences() );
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

    // #647: change the edition before creating any controls. Each scenario still starts in a live editing session.
    private StudioWindow OpenComposedStudio( Action<IServiceCollection> configure )
    {
        var runtime = StudioRuntime.Create( configure: services =>
        {
            Scripted( services );
            configure( services );
        } );
        var studio = Track( new StudioWindow( runtime, "edit" ) );
        studio.Show();
        Pump( studio.LoadDemoLiveAsync() );
        return studio;
    }

    private void RibbonRegistrations()
    {
        // #647: contributions from unrelated features have stable placement, can share a router target,
        // and do not require edits to the workspace that displays the tab.
        Test( "Ribbon registrations order additional groups and route through the current editor",
            () =>
        {
            var studio = OpenComposedStudio( services =>
            {
                services.AddRibbonGroup( StudioRibbonTab.References, "second", 15, () =>
                    new( UiText.View, 1, new RibbonButton( "maximize-editor", UiText.MaximizeEditor, "fit-width", RibbonCommandSize.Small ) ) );
                services.AddRibbonGroup( StudioRibbonTab.References, "first", 15, () =>
                    new( UiText.Workspace, 1, new RibbonButton( "maximize-editor", UiText.MaximizeEditor, "fit-width", RibbonCommandSize.Large ) ) );
            } );
            var tab = SelectRibbonPage( studio, StudioRibbonTab.References );
            var strip = ( RibbonStrip ) tab.Content!;
            var labels = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName ).Take( 4 );
            Check( labels.SequenceEqual( [ UiText.RibbonNotes, UiText.Workspace, UiText.View, UiText.RibbonCitations ] ) );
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

        // #647/#412: restoring a built-in layout without its preferred tab must leave a usable
        // View tab. A missing presentation does not remove the feature's independent commands.
        Test( "Ribbon registrations fall back to View without the preferred page",
            () =>
        {
            var studio = OpenComposedStudio( services =>
            {
                services.Remove( services.Single( entry => entry.ImplementationInstance is RibbonPage { Tab: StudioRibbonTab.Automation } ) );
            } );
            Execute( studio, "workspace-automation" );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.Automation );
            Check( studio.Ribbon.Items.OfType<TabItem>().All( item => !Equals( item.Tag, StudioRibbonTab.Automation ) ) );
            Check( studio.Ribbon.SelectedItem is TabItem { Tag: StudioRibbonTab.View, IsVisible: true } );
            Check( studio.CommandUnavailable( "automation-dry-run" ) == UiText.AutomationPlanEmpty );
            Execute( studio, "workspace-edit" );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.Edit );
        } );

        // #647 and the V8.2 application menu (2ff77b26): localized captions are not identities.
        // An extra section with the same heading cannot duplicate Settings or bypass command routing.
        Test( "Application menu registrations preserve one Settings menu when two captions match",
            () =>
        {
            var studio = OpenComposedStudio( services =>
            {
                services.AddSingleton( new ApplicationMenuSection( "additional", 5, () => UiText.MenuApplication ) );
                services.AddSingleton( new MenuPlacement( "additional", "maximize-editor", 10, () => UiText.MaximizeEditor ) );
                services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "theme-graphite", 15, () => UiText.Graphite ) );
            } );
            Execute( studio, "application-menu" );
            Dispatcher.UIThread.RunJobs();
            var settings = studio.Commands[ "settings" ].OfType<Button>().Single();
            var choices = settings.ContextMenu!.Items.OfType<MenuItem>().ToArray();
            Check( studio.Commands[ "theme-graphite" ].Contains( choices[ 1 ] ) );
            Check( Equals( choices[ 1 ].Header, UiText.Graphite ) );
            var action = ( ( StackPanel ) settings.Parent! ).Children.OfType<Button>().First();
            Check( Equals( action.Tag, "maximize-editor" ) && !studio.EditorMaximized );
            action.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( studio.EditorMaximized );
        } );

        // #647: an absent feature leaves no empty contextual tab, duplicate identities and obsolete
        // aliases are rejected, and the same group ID on two different tabs remains valid.
        Test( "Ribbon registrations reject conflicting placements and omit empty contextual tabs",
            () =>
        {
            ContextRibbonTab table = new( StudioRibbonTab.Table, 10, () => UiText.Table );
            ContextRibbonTab image = new( StudioRibbonTab.Image, 20, () => UiText.Image );
            RibbonSection section = new( table.Tab, "editing", 10, () => throw new InvalidOperationException() );
            var registry = RibbonModule.Compose( [ image, table ], [ section, section with
            {
                Tab = StudioRibbonTab.Home
            } ] );
            Check( registry.ContextTabs.SequenceEqual( [ table ] ) );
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
            return;

            void Refused( ContextRibbonTab[] tabs, RibbonSection[] sections, StudioRibbonTab invalid )
            {
                try
                {
                    _ = RibbonModule.Compose( tabs, sections );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == UiText.Format( UiText.InvalidRibbonRegistration, invalid ) );
                    return;
                }
                Check( false );
            }
        } );
    }
}
