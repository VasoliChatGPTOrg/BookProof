using Avalonia.Automation;
using Avalonia.Media.Imaging;

internal sealed partial class GuiSuite
{
    internal int RenderRibbonCaptures( string output )
    {
        Directory.CreateDirectory( output );
        CaptureRibbonSurfaces( output );
        return failed == 0 ? 0 : 1;
    }

    private void CaptureRibbonSurfaces( string? output = null )
    {
        Test( "The live StudioWindow renders the ribbon, galleries, appearance and definition editors",
            () =>
        {
            var studio = StartupDemo();
            ResizeStudio( studio, 1440 );
            Execute( studio, "mode-edit" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-design", "continuous" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 1 );
            var initial = Snapshot( studio.Session.Project.After! );

            void Frame( TopLevel surface, string name )
            {
                Dispatcher.UIThread.RunJobs();
                surface.UpdateLayout();
                if ( output is null )
                    return;
                using var bitmap = surface.CaptureRenderedFrame() ?? throw new InvalidOperationException( "No rendered frame for " + name );
                bitmap.Save( Path.Combine( output, name + ".png" ), PngBitmapEncoderOptions.Default );
            }

            void FlyoutFrame( Control content, string name )
            {
                var top = TopLevel.GetTopLevel( content ) ?? throw new InvalidOperationException( "Detached popup " + name );
                Frame( studio, name );
                if ( top != studio )
                {
                    Frame( top, name + "-popup" );
                }
            }

            void OpenGallery( StudioRibbonTab tab, string groupName, string title, string name )
            {
                var group = OpenRibbonGroup( SelectRibbonPage( studio, tab ), groupName );
                var trigger = group.GetVisualDescendants().OfType<Button>()
                    .First( button => AutomationProperties.GetName( button ) == title && button.Flyout is Flyout );
                var menu = ( Flyout ) trigger.Flyout!;
                menu.ShowAt( trigger );
                Dispatcher.UIThread.RunJobs();
                FlyoutFrame( ( Control ) menu.Content!, name );
                menu.Hide();
            }

            void DialogFrame( Window dialog, string name )
            {
                Track( dialog ).Show( studio );
                Frame( dialog, name );
                dialog.Close();
            }

            foreach ( var ( id, scheme ) in StudioThemes.Choices.Where( choice => choice.Preference != AppearancePreference.System ) )
            {
                Execute( studio, id );
                SelectRibbonPage( studio, StudioRibbonTab.Home );
                Frame( studio, "home-" + scheme.ToString().ToLowerInvariant() );
            }
            Execute( studio, "theme-light", "application-menu" );
            var save = studio.Commands[ "save" ].OfType<Button>().Single( button => !button.Classes.Contains( "studio-icon-command" ) );
            FlyoutFrame( save, "application-menu" );
            KeyStroke( TopLevel.GetTopLevel( save )!, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            OpenGallery( StudioRibbonTab.Styles, UiText.RibbonStyleGallery, UiText.RibbonMoreStyles, "styles-expanded" );
            OpenGallery( StudioRibbonTab.Design, UiText.RibbonBookThemeGallery, UiText.RibbonMoreThemes, "design-expanded" );
            OpenGallery( StudioRibbonTab.Design, UiText.RibbonColors, UiText.RibbonColors, "book-colors" );
            OpenGallery( StudioRibbonTab.View, UiText.Appearance, UiText.ApplicationTheme, "appearance" );
            DialogFrame( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ), "style-editor" );
            DialogFrame( new DesignDefinitionDialog( BookThemes.Presets[ 0 ], false ), "design-editor" );
            var reading = Track( new ReadingSettingsDialog( new() ) );
            reading.Show( studio );
            var choices = reading.GetVisualDescendants().OfType<ComboBox>().Single( box => AutomationProperties.GetName( box ) == UiText.RibbonReadingStyle );
            choices.SelectedItem = choices.Items.OfType<ViewChoice<ReadingScheme>>().Single( choice => choice.Value == ReadingScheme.Sepia );
            Frame( reading, "reading-settings" );
            var sample = reading.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-design-paper" ) );
            Check( Equals( sample.Background, reading.FindResource( "Studio.Document.SepiaPaper" ) ) );
            reading.Close();
            SelectRibbonPage( studio, StudioRibbonTab.Proofing );
            Frame( studio, "review" );
            Execute( studio, "two-way" );
            SelectRibbonPage( studio, StudioRibbonTab.Compare );
            Frame( studio, "compare-two-way" );
            Execute( studio, "three-way" );
            Frame( studio, "compare-three-way" );
            Check( Preserved( studio.Session.Project.After!, initial ) );
            studio.CloseTestSession();
        } );
    }
}
