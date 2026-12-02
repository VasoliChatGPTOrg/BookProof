using System.Text.Json.Nodes;
using Avalonia.Automation;

internal sealed partial class GuiSuite
{
    private void LayoutReport()
    {
        Test( "The layout report flags a clipped command and an unnamed input but accepts scrolled and labeled content",
            () =>
        {
            var clippedCommand = new Button
            {
                Content = "Clipped command",
                Width = 160
            };
            var unnamedInput = new TextBox
            {
                Width = 60
            };
            var labeledInput = new TextBox
            {
                Width = 60
            };
            AutomationProperties.SetName( labeledInput, "Labeled input" );
            var scrolledCommand = new Button
            {
                Content = "Scrolled command",
                Margin = new Thickness( 0, 400, 0, 0 )
            };
            var fixture = Track( new Window
            {
                Width = 400,
                Height = 200,
                Content = new StackPanel
                {
                    Children =
                    {
                        new Border
                        {
                            Width = 80, ClipToBounds = true, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Child = clippedCommand
                        },
                        unnamedInput,
                        labeledInput,
                        new ScrollViewer
                        {
                            Height = 60, Content = scrolledCommand
                        }
                    }
                }
            } );
            fixture.Show();
            Dispatcher.UIThread.RunJobs();
            fixture.UpdateLayout();

            var controls = GuiCaptureReport.Describe( fixture );
            JsonNode Reported( string key, string value ) => controls.Single( control => control![ key ]?.GetValue<string>() == value )!;
            bool Flag( JsonNode control, string flag ) => control[ flag ]!.GetValue<bool>();

            Check( Flag( Reported( "text", "Clipped command" ), "clipped" ), "A command cut off by a fixed border was not reported" );
            Check( controls.Count( control => Flag( control!, "unnamed" ) ) == 1, "Exactly the unlabeled input lacks an accessible name" );
            Check( !Flag( Reported( "automationName", "Labeled input" ), "unnamed" ), "A labeled input was reported as unnamed" );
            var scrolled = controls.SingleOrDefault( control => control![ "text" ]?.GetValue<string>() == "Scrolled command" );
            Check( scrolled is null || !Flag( scrolled, "clipped" ), "Content hidden by a scroll viewport was reported as clipped" );
            fixture.Close();
        } );

        Test( "Every ribbon tab, the comparison workspace and the style editor expose no clipped or unnamed controls",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "mode-edit" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-design", "continuous" );
            studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), 1 );
            var initial = Snapshot( studio.Session.Project.After! );

            void Clean( TopLevel surface, string name )
            {
                Dispatcher.UIThread.RunJobs();
                surface.UpdateLayout();
                var findings = GuiCaptureReport.Describe( surface )
                    .Where( control => control![ "clipped" ]!.GetValue<bool>() || control[ "unnamed" ]!.GetValue<bool>() )
                    .Select( control => control![ "type" ] + " " + ( control[ "name" ] ?? control[ "automationName" ] ?? control[ "text" ] ) + " " + control[ "bounds" ]!.ToJsonString() )
                    .ToArray();
                Check( findings.Length == 0, name + " has clipped or unnamed controls: " + string.Join( "; ", findings ) );
            }

            foreach ( var ( size, width ) in CaptureWidths )
            {
                ResizeStudio( studio, width );
                foreach ( var tab in studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible && tab.Tag is StudioRibbonTab ) )
                {
                    SelectRibbonPage( studio, ( StudioRibbonTab ) tab.Tag! );
                    Clean( studio, tab.Tag + " at the " + size + " width" );
                }
            }

            ResizeStudio( studio, 1440 );
            Execute( studio, "two-way" );
            Clean( studio, "Two-way comparison" );
            Execute( studio, "three-way" );
            Clean( studio, "Three-way comparison" );
            var editor = Track( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) );
            editor.Show( studio );
            Clean( editor, "Style editor" );
            editor.Close();
            Check( Preserved( studio.Session.Project.After!, initial ) );
            studio.CloseTestSession();
        } );
    }
}
