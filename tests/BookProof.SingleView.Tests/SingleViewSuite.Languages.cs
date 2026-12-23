using System.Globalization;
using Avalonia.Automation;
using Avalonia.Interactivity;
using Avalonia.Media;
using Vipl.BookProof.App;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.View.TestFixtures;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    internal void RightToLeftWorkspace( string name, int width, int height )
    {
        var ( language, defaultLanguage, formatting, defaultFormatting ) =
            ( CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentUICulture, CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture );
        var ( view, host, studio ) = Open( width, height, true );
        try
        {
            var command = studio.ExecuteAsync( "interface-language" );
            Wait( () => host.GetVisualDescendants().OfType<ListBox>().Any( list => list.Name == "InterfaceLanguages" ) ? null : Task.Delay( 1, TestContext.Current.CancellationToken ) );
            Settle( view );
            report?.Add( view, "languages-" + name, "single-view", "light" );
            var languages = host.GetVisualDescendants().OfType<ListBox>().Single( list => list.Name == "InterfaceLanguages" );
            languages.SelectedItem = languages.Items.OfType<ListBoxItem>().Single( item => AutomationProperties.GetName( item ) == "עברית, Modern Hebrew" );
            host.GetVisualDescendants().OfType<Button>().Single( button => button.Name == "InterfaceLanguageApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Await( command );
            var translated = ( StudioWindow ) host.Workspace!;
            Assert.NotSame( studio, translated );
            Await( translated.AdoptionTask );
            Await( translated.WhenIdleAsync() );
            Settle( view );
            var onScreen = OnScreen( translated );
            Assert.True( translated.FlowDirection == FlowDirection.RightToLeft && Math.Abs( onScreen.Width - width ) < 1 && Math.Abs( onScreen.Height - height ) < 1, "The mirrored workspace covers " + onScreen );
            Assert.All( translated.GetVisualDescendants().OfType<DocumentFlowPanel>(), flow => Assert.Equal( FlowDirection.LeftToRight, flow.FlowDirection ) );
            report?.Add( view, "rtl-" + name, "single-view", "light" );
        }
        finally
        {
            File.Delete( studio.UiLanguage.SettingsPath );
            ( CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentUICulture, CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture ) =
                ( language, defaultLanguage, formatting, defaultFormatting );
            InterfacePresentation.Apply( Application.Current!, InterfaceLocales.English );
            view.Close();
        }
    }
}
