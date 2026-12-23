using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>A menu button of the print ribbon in a window, opened and used as a person does (#415 and #416: "compact ... dropdown").</summary>
internal sealed class RibbonMenu : IDisposable
{
    private readonly Window _window;

    public RibbonMenu( PrintSettingsPanel panel, string command, Action<string, PaperCatalogStart>? openCatalog = null )
    {
        // The button opens a flyout, which needs the overlay layer of a templated window.
        LoadStyles( true );
        PrintProfileEditor editor = new( panel, _ =>
        {
        }, Nothing, Nothing );
        Dictionary<string, Control> tracked = [];
        Ribbon = new( () => editor,
            tracked.Add,
            Host,
            Host,
            Host,
            openCatalog ?? ( ( _, _ ) => throw new NotSupportedException() ),
            ( _, _ ) => throw new NotSupportedException(),
            ( _, title, _ ) => title );
        Opener = Assert.IsType<SplitButton>( Ribbon.Create( new( command, PrintRibbonSize.Large ) ) );
        Assert.Same( Opener, tracked[ command ] );
        Assert.Equal( command, Opener.Tag );
        _window = new()
        {
            Width = 900,
            Height = 700,
            Content = Opener
        };
        _window.Show();
        return;

        Button Host( PrintRibbonCommand placed )
        {
            Placed.Add( placed );
            return new();
        }

        static void Nothing()
        {
        }
    }

    public PrintRibbonView Ribbon { get; }

    public SplitButton Opener { get; }

    /// <summary>The commands the menu asked the host for a button of its own for.</summary>
    public List<PrintRibbonCommand> Placed { get; } = [];

    private Flyout Flyout => Assert.IsType<Flyout>( Opener.Flyout );

    /// <summary>The choices of the menu as they are listed now.</summary>
    public Button[] Choices => [ .. Buttons.Where( button => button.Tag is string ) ];

    public string[] Marked => [ .. Choices.Where( choice => choice.Classes.Contains( StudioClasses.Selected ) ).Select( choice => ( string ) choice.Tag! ) ];

    private IEnumerable<Button> Buttons => ( ( Control ) Flyout.Content! ).GetLogicalDescendants().OfType<Button>();

    /// <summary>Loads the English texts and the styles of the module, below a theme where the check needs templated controls.</summary>
    public static void LoadStyles( bool templated = false )
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        if ( templated )
        {
            Application.Current!.Styles.Insert( 0, new FluentTheme() );
        }

        Application.Current!.Styles.Add( new PrintSetupModule().CreateStyles() );
    }

    public void Open()
    {
        Opener.RaiseEvent( new RoutedEventArgs( SplitButton.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Flyout.IsOpen );
    }

    /// <summary>Clicks one choice, which closes the menu.</summary>
    public void Choose( string id ) => Use( Choices.Single( choice => Equals( choice.Tag, id ) ) );

    /// <summary>Clicks a line below the choices by its label, which closes the menu.</summary>
    public void Follow( string label ) => Use( Buttons.Single( button => button.GetLogicalDescendants().OfType<TextBlock>().Any( text => text.Text == label ) ) );

    public void Dispose() => _window.Close();

    private void Use( Button button )
    {
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.False( Flyout.IsOpen );
    }
}
