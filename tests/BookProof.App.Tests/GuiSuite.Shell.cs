using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;
using SourceTextArea = AvaloniaEdit.Editing.TextArea;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    /// <summary>Runs a check that changes the interface language, then restores the thread cultures and removes the saved choice.</summary>
    private protected void WithInterfaceLanguageRestored( Action check )
    {
        var interfaceCulture = CultureInfo.CurrentUICulture;
        var defaultInterfaceCulture = CultureInfo.DefaultThreadCurrentUICulture;
        try
        {
            check();
        }
        finally
        {
            CultureInfo.CurrentUICulture = interfaceCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultInterfaceCulture;
            File.Delete( Path.Combine( TempDirectory, "interface-language.json" ) );
        }
    }

    /// <summary>
    /// Runs a themed check once in English and once in Serbian Latin, then restores the interface culture and the light theme.
    /// A step shared by the localized review checks (#675 test duplication); each check states its own provenance.
    /// </summary>
    private protected static void InEnglishAndSerbian( Action check )
    {
        try
        {
            InEachLanguage( [ "en", "sr-Latn" ], _ => check() );
        }
        finally
        {
            StudioAppearance.Show( AppearancePreference.Light );
        }
    }

    /// <summary>Runs a check once in each interface language, which it receives, and then restores the language.</summary>
    private protected static void InEachLanguage( string[] languages, Action<string> check )
    {
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            foreach ( var language in languages )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                check( language );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    /// <summary>The platform's command key as a raw modifier: Cmd on macOS, Ctrl elsewhere, as the shortcuts under test expect.</summary>
    private protected static RawInputModifiers CommandKey => ShortcutConvention.Current.MacOS ? RawInputModifiers.Meta : RawInputModifiers.Control;

    /// <summary>The platform's command key as a key event modifier.</summary>
    private protected static KeyModifiers CommandKeyModifiers => ShortcutConvention.Current.CommandKey;

    /// <summary>
    /// The command key of the platform's text-editing shortcuts, which native text boxes use for copy, cut and paste. The headless
    /// test platform keeps its own configuration, so this can differ from the application's command key there.
    /// </summary>
    private protected static RawInputModifiers TextBoxCommandKey =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers == KeyModifiers.Meta ? RawInputModifiers.Meta : RawInputModifiers.Control;

    /// <summary>Saves the project under the test folder and opens it again in the same window.</summary>
    private protected void ReopenProject( StudioWindow studio, string name )
    {
        var path = Path.Combine( TempDirectory, name );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
    }

    /// <summary>
    /// Writes the session's project under the test folder, without the Save command, and opens it in a second Compare
    /// window, which the caller closes together with <paramref name="studio"/>.
    /// </summary>
    private protected StudioWindow RestoreInSecondWindow( StudioWindow studio, string name )
    {
        var path = Path.Combine( TempDirectory, name );
        Pump( studio.Session.Project.SaveAsync( path ) );
        var restored = OpenStudio();
        Pump( restored.LoadProjectLiveAsync( path ) );
        return restored;
    }

    /// <summary>
    /// Saves the project and exports the Revision under the test folder with the base name <paramref name="name"/>, then
    /// reads the saved project and the exported book back from disk.
    /// </summary>
    private protected ( ReviewProject Project, Book Revision ) SaveAndExport( StudioWindow studio, string name )
    {
        var project = Path.Combine( TempDirectory, name + ReviewProject.FileExtension );
        var epub = Path.Combine( TempDirectory, name + ".epub" );
        Pump( studio.SaveProjectToAsync( project ) );
        Pump( studio.ExportRevisionToAsync( epub ) );
        var opening = ReviewProject.LoadAsync( project );
        Pump( opening );
        var reading = Book.LoadAsync( epub );
        Pump( reading );
        return ( opening.GetAwaiter().GetResult(), reading.GetAwaiter().GetResult() );
    }

    /// <summary>A 1440 DIP workspace with two navigation books and a check that neither book's bytes changed since.</summary>
    private protected ( StudioWindow Studio, Func<bool> BooksPreserved ) OpenTwoNavigationBooks() => OpenNavigationBooks( NavigationBook() );

    /// <summary>A 1440 DIP workspace with a navigation original and the given revision, and a check that neither book's bytes changed since.</summary>
    private protected ( StudioWindow Studio, Func<bool> BooksPreserved ) OpenNavigationBooks( Book revisionBook )
    {
        var studio = OpenBooks( NavigationBook(), revisionBook );
        ResizeStudio( studio, 1440 );
        var original = Snapshot( studio.Session.Project.Before! );
        var revision = Snapshot( studio.Session.Project.After! );
        return ( studio, () => Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) );
    }

    private protected const int BytesPerPixel = 4;

    /// <summary>The ids of the supplied icon geometries, in the order of the icon manifest.</summary>
    private protected string[] ManifestIconIds()
    {
        using var manifest = JsonDocument.Parse( File.ReadAllText( Path.Combine( RepositoryRoot, "src/BookProof.UI/Assets/Icons/icons.json" ) ) );
        return
        [
            .. manifest.RootElement.GetProperty( "icons" )
                .EnumerateArray()
                .Select( icon => icon.GetProperty( "id" ).GetString()! )
        ];
    }

    private protected static PlatformColorValues HighContrastPlatform( PlatformThemeVariant brightness ) => new()
    {
        ThemeVariant = brightness,
        ContrastPreference = ColorContrastPreference.High
    };

    /// <summary>The visual rendered at a display scale, as premultiplied BGRA bytes.</summary>
    private protected static byte[] RenderPixels( Visual visual, double scale, out int stride )
    {
        var size = new PixelSize( ( int ) Math.Ceiling( visual.Bounds.Width * scale ), ( int ) Math.Ceiling( visual.Bounds.Height * scale ) );
        using var bitmap = new RenderTargetBitmap( size, new Vector( 96 * scale, 96 * scale ) );
        bitmap.Render( visual );
        stride = size.Width * BytesPerPixel;
        var pixels = new byte[ stride * size.Height ];
        var handle = GCHandle.Alloc( pixels, GCHandleType.Pinned );
        try
        {
            bitmap.CopyPixels( new PixelRect( size ), handle.AddrOfPinnedObject(), pixels.Length, stride );
        }
        finally
        {
            handle.Free();
        }

        return pixels;
    }
}
