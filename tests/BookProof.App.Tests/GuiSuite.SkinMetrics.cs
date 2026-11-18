using Avalonia.VisualTree;

internal sealed partial class GuiSuite
{
    private void SkinMetrics()
    {
        Test( "Workspace skin controls shell defaults and updates ribbon density in an open window",
            () =>
        {
            const string workspace = "Studio.Layout.Shell.WorkspaceColumns";
            const string ribbon = "Studio.Layout.Ribbon.CommandGap";
            var resources = Application.Current!.Resources;
            try
            {
                resources[ workspace ] = "280,5,*,5,260";
                resources[ ribbon ] = 5d;
                var studio = OpenStudio();
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                Check( studio.Body.ColumnDefinitions[ 0 ].Width.Value == 280 );
                var commands = studio.Ribbon.GetVisualDescendants().OfType<StackPanel>()
                    .First( container => container.Classes.Contains( "studio-ribbon-commands" ) );
                Check( commands.Spacing == 5 );
                resources[ ribbon ] = 9d;
                Dispatcher.UIThread.RunJobs();
                Check( commands.Spacing == 9 && studio.Body.ColumnDefinitions[ 0 ].Width.Value == 280 );
                studio.CloseTestSession();
            }
            finally
            {
                resources.Remove( workspace );
                resources.Remove( ribbon );
            }
        } );

        Test( "Skin resources set dialog defaults and live constraints while preserving user sizing and dark appearance",
            () =>
        {
            var owner = OpenStudio();
            const string key = "Studio.Layout.SourceViewDialog.Width";
            const string minimum = "Studio.Layout.SourceViewDialog.MinWidth";
            var resources = Application.Current!.Resources;
            try
            {
                resources[ key ] = 610d;
                resources[ minimum ] = 460d;
                var dialog = Track( new SourceViewDialog( new( 13, 1, false ) ) );
                dialog.Show( owner );
                Dispatcher.UIThread.RunJobs();
                Check( dialog.Width == 610 && dialog.MinWidth == 460 );
                resources[ key ] = 660d;
                resources[ minimum ] = 480d;
                Dispatcher.UIThread.RunJobs();
                Check( dialog.MinWidth == 480 );
                StudioAppearance.Apply( AppearancePreference.Dark, false );
                Dispatcher.UIThread.RunJobs();
                Check( dialog.MinWidth == 480 );
                dialog.Width = 720;
                resources[ key ] = 680d;
                Dispatcher.UIThread.RunJobs();
                Check( dialog.Width == 720, "A skin update must not override local user sizing." );
                dialog.Close();
                var next = Track( new SourceViewDialog( new( 13, 1, false ) ) );
                next.Show( owner );
                Dispatcher.UIThread.RunJobs();
                Check( next.Width == 680 && next.MinWidth == 480 );
                next.Close();
            }
            finally
            {
                resources.Remove( key );
                resources.Remove( minimum );
            }
            owner.CloseTestSession();
        } );

        Test( "All specialized dialog constructors accept dimension overrides from their named skin roles",
            () =>
        {
            var owner = OpenStudio();
            var source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Text</p></body></html>";
            var target = SourceLanguage.Describe( source, source.IndexOf( "Text", StringComparison.Ordinal ), source.IndexOf( "Text", StringComparison.Ordinal ) );
            ( string Role, Func<Window> Create )[] cases = [
                ( "SourceLineDialog", () => new SourceLineDialog( "chapter.xhtml", [ 20, 30 ], new( 1, 1 ) ) ),
                ( "SourceCleanupDialog", () => new SourceCleanupDialog( source ) ),
                ( "StyleEditorDialog", () => new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) ),
                ( "PresentationDialog", () => new PresentationDialog( new(), 1 ) ),
                ( "PdfRegionDialog", () => new PdfRegionDialog( new( new string( 'a', 64 ), 1, .1, .1, .5, .5 ), 3 ) ),
                ( "SourceViewDialog", () => new SourceViewDialog( new( 13, 1, false ) ) ),
                ( "SourceTagDialog", () => new SourceTagDialog( true ) ),
                ( "LanguageDialog", () => new LanguageDialog( "chapter.xhtml", target, true ) ),
                ( "CommandPaletteWindow", () => new CommandPaletteWindow( _ => [] ) )
            ];
            foreach ( var ( role, create ) in cases )
            {
                var key = "Studio.Layout." + role + ".Width";
                try
                {
                    Application.Current!.Resources[ key ] = 1150d;
                    var dialog = Track( create() );
                    dialog.Show( owner );
                    Dispatcher.UIThread.RunJobs();
                    Check( dialog.Width == 1150, role + " ignored its skin width." );
                    dialog.Close();
                }
                finally
                {
                    Application.Current!.Resources.Remove( key );
                }
            }
            owner.CloseTestSession();
        } );

        Test( "Shared command geometry and new floating tools use skin metrics without hardcoded constructor sizes",
            () =>
        {
            var studio = OpenStudio();
            var resources = Application.Current!.Resources;
            var keys = new[]
            {
                "Studio.Layout.Command.MinHeight", "Studio.Layout.FloatingToolWindow.Width", "Studio.Layout.FloatingToolWindow.MinWidth"
            };
            try
            {
                resources[ keys[ 0 ] ] = 38d;
                resources[ keys[ 1 ] ] = 1120d;
                resources[ keys[ 2 ] ] = 390d;
                Dispatcher.UIThread.RunJobs();
                Check( studio.Commands[ "save" ].OfType<Button>().All( button => button.MinHeight == 38 ) );
                var root = new Grid();
                var owner = Track( new Window
                {
                    Content = root
                } );
                owner.Show();
                var dock = DockTools( owner, root, ( "find", "Find", new TextBox() ) );
                dock.Float( "find" );
                var floating = dock.FloatingWindow( "find" )!;
                Check( floating.Width == 1120 && floating.MinWidth == 390 );
                floating.Width = 970;
                floating.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                Check( floating.ClientSize.Width == 970, "Wait for the native resize before capturing saved tool bounds." );
                dock.Dock( "find", DockRegion.Left );
                resources[ keys[ 1 ] ] = 1180d;
                dock.Float( "find" );
                Check( dock.FloatingWindow( "find" )!.Width == 970, "Saved tool bounds must take priority over new skin defaults." );
                dock.Dock( "find", DockRegion.Left );
                owner.Close();
            }
            finally
            {
                foreach ( var key in keys )
                {
                    resources.Remove( key );
                }
            }
            studio.CloseTestSession();
        } );
    }
}
