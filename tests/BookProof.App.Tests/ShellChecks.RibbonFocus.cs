using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    private const int MaximumPageStops = 200;
    private const double NarrowPage = 300;

    // #746, "at 900 px move overflow to More once" and "verify … keyboard focus". A group changes its content when it folds, and the focus left the
    // window with the old content, so the next Tab started again at the application menu. A background check that changed the width of one command
    // was enough for that in the Review workspace at 900 pixels.
    [ AvaloniaFact( DisplayName = "The keyboard stays in the ribbon while its groups fold, move into More groups and open again" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void FocusStaysWhileGroupsFold()
    {
        var studio = OpenDemoDesign();
        var ( folded, moved ) = ( 0, 0 );
        foreach ( var tab in ShowEachRibbonTab( studio, WideRibbon ) )
        {
            var page = ( RibbonStrip ) ( ( TabItem ) studio.Ribbon.SelectedItem! ).Content!;
            foreach ( var group in page.Groups )
            {
                if ( group.GetVisualDescendants().OfType<Control>().FirstOrDefault( control => control is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } ) is not { } command )
                    continue;
                Assert.True( command.Focus( NavigationMethod.Tab ), $"{tab}: {group.Label} cannot have the focus" );
                Resize( CompactRibbon );
                folded += group.Size == RibbonGroupSize.Collapsed ? 1 : 0;
                StaysIn( group, $"{tab}: the focus left {group.Label} at {CompactRibbon}" );

                // The window itself does not become this narrow on a desktop.
                page.Measure( new( NarrowPage, double.PositiveInfinity ) );
                moved += group.IsVisible ? 0 : 1;
                StaysIn( group.IsVisible ? group : page.OverflowButton!, $"{tab}: the focus left {group.Label} at {NarrowPage}" );

                Resize( WideRibbon );
                StaysIn( page, $"{tab}: the focus left the page after {group.Label} at {WideRibbon}" );
            }
        }
        Assert.True( folded > 5 && moved > 5, $"{folded} groups folded and {moved} moved into More groups" );
        studio.CloseTestSession();
        return;

        void Resize( double width )
        {
            ResizeStudio( studio, width );
            Dispatcher.UIThread.RunJobs();
        }

        void StaysIn( Control owner, string fault )
        {
            var focused = studio.FocusManager.GetFocusedElement() as Control;
            var stays = focused is not null && focused.GetSelfAndVisualAncestors().Contains( owner ) && focused.Classes.Contains( ":focus-visible" );
            Assert.True( stays, $"{fault} for {focused?.GetType().Name ?? "nothing"}" );
        }
    }

    // #709, "Localize user-visible text, tooltips and accessible names. Verify focus order, keyboard-only operation", "usable pointer
    // targets" and "Check all 27 ribbon tabs"; #709 also asks to keep actions that cannot run visibly unavailable. The matrix of the workspaces checks the layout of each page; this walk uses the keyboard alone, in an interface that
    // reads from the left and in one that reads from the right.
    [ AvaloniaTheory( DisplayName = "Tab reaches every available control of all 27 ribbon pages, each is large enough to press, and an unavailable command says why" ) ]
    [ InlineData( "Srpski (latinica)" ) ]
    [ InlineData( "Modern Hebrew" ) ]
    public void EveryRibbonPageServesTheKeyboard( string language ) => WithInterfaceLanguageRestored( () =>
    {
        var studio = OpenContextRibbonBook();
        Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
        studio = language == "Modern Hebrew" ? ChooseLanguage( studio, language ) : HandOver( studio, "interface-language-serbian" );
        // Everything after the start of the application reads the language that applies to the whole process.
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture!;
        var history = studio.Session.HistoryCount;
        var faults = new List<string>();
        foreach ( var tab in ShowEveryRibbonPage( studio, 1680 ) )
        {
            WalkPage( tab );
        }

        Assert.True( faults.Count == 0, $"{faults.Count} faults: " + string.Join( "; ", faults ) );
        Assert.Equal( history, studio.Session.HistoryCount );
        Assert.False( studio.Session.HasDrafts );
        studio.CloseTestSession();
        return;

        void WalkPage( StudioRibbonTab tab )
        {
            var page = ( RibbonStrip ) ( ( TabItem ) studio.Ribbon.SelectedItem! ).Content!;
            var reached = Reached( page );
            foreach ( var control in Commands( page ) )
            {
                var stops = reached.Count( stop => stop.GetSelfAndVisualAncestors().Contains( control ) );
                var name = AutomationProperties.GetName( control ) ?? control.Name ?? control.GetType().Name;
                if ( control.IsEffectivelyEnabled ? stops == 0 : stops > 0 )
                {
                    faults.Add( $"{tab}: {name} is {( control.IsEffectivelyEnabled ? "available and never reached" : "unavailable and reached" )}" );
                }

                if ( string.IsNullOrWhiteSpace( AutomationProperties.GetName( control ) ) )
                {
                    faults.Add( $"{tab}: {name} has no accessible name" );
                }

                if ( !control.IsEffectivelyEnabled && control is ComboBox or TextBox or NumericUpDown )
                {
                    faults.AddRange( OwnSurfaces( control ).Select( color => $"{tab}: {name} is unavailable and filled with {color}" ) );
                }
                if ( control.Tag is not string id || !studio.HandlesCommand( id ) )
                    continue;
                if ( control.IsEffectivelyEnabled )
                {
                    if ( studio.CommandUnavailable( id ) is { } hidden )
                    {
                        faults.Add( $"{tab}: {name} ({id}) looks available: {hidden}" );
                    }
                    continue;
                }

                // Only its ink fades: a box of its own would make it stand out among the flat commands. The choices of a gallery are boxes.
                if ( ( control is SplitButton || control.Classes.Contains( StudioClasses.Command ) ) && control.GetVisualDescendants().OfType<ContentPresenter>().Any( Boxed ) )
                {
                    faults.Add( $"{tab}: {name} ({id}) is unavailable and has a surface or a frame of its own" );
                }
                ToolTip.SetIsOpen( control, true );
                if ( studio.CommandUnavailable( id ) is not { } reason || ( ToolTip.GetTip( control ) as string )?.Contains( reason, StringComparison.Ordinal ) != true )
                {
                    faults.Add( $"{tab}: {name} ({id}) does not say why it is unavailable" );
                }
                ToolTip.SetIsOpen( control, false );
                Assert.DoesNotContain( Environment.NewLine, ToolTip.GetTip( control ) as string, StringComparison.Ordinal );
            }

            // The parts of a field and the halves of a split button are targets of their own. The paging arrows of a gallery are smaller,
            // because the button beside them opens all of its choices (WCAG 2.5.8, equivalent control).
            var target = StudioLayout.Number( "Target.Minimum", studio );
            faults.AddRange( page.GetVisualDescendants()
                .OfType<Control>()
                .Where( control => control is Button or ComboBox or TextBox && !control.Classes.Contains( StudioClasses.GalleryArrow ) )
                .Where( control => control.IsEffectivelyVisible && ( control.Bounds.Width < target || control.Bounds.Height < target ) )
                .Select( control => $"{tab}: {AutomationProperties.GetName( control ) ?? control.Name} is a target of {control.Bounds.Size}" ) );
            faults.AddRange( reached.Where( stop => stop is not TextBox && stop.FocusAdorner is null ).Select( stop => $"{tab}: {stop.Name ?? stop.GetType().Name} hides its focus" ) );
        }

        List<Control> Reached( RibbonStrip page )
        {
            var stops = new List<Control>();
            Assert.True( ( ( TabItem ) studio.Ribbon.SelectedItem! ).Focus( NavigationMethod.Tab ) );
            for ( var stop = 0; stop < MaximumPageStops; stop ++ )
            {
                KeyStroke( studio, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null );
                if ( studio.FocusManager.GetFocusedElement() is not Control focused || !focused.GetVisualAncestors().Contains( studio.Ribbon ) )
                    break;
                if ( focused.GetVisualAncestors().Contains( page ) )
                {
                    stops.Add( focused );
                }
            }
            return stops;
        }

        // A field that cannot be used looks like the fields beside it, as in V18; the gray box of the base theme read as a pressed button.
        IEnumerable<Color> OwnSurfaces( Control field ) => field.GetVisualDescendants()
            .OfType<Border>()
            .Where( part => part is { IsEffectivelyVisible: true, Background: ISolidColorBrush { Color.A: > 0 } } )
            .Select( part => ( ( ISolidColorBrush ) part.Background! ).Color )
            .Except( new[] { "ComboBoxBackground", "TextControlBackground" }.Select( key => ( ( ISolidColorBrush ) studio.FindResource( studio.ActualThemeVariant, key )! ).Color ) );

        static bool Boxed( ContentPresenter part ) => part.Background is ISolidColorBrush { Color.A: > 0 } || part.BorderThickness != default && part.BorderBrush is ISolidColorBrush { Color.A: > 0 };

        // The parts of a field, such as the arrows of a number, belong to the field that holds them.
        static IEnumerable<Control> Commands( RibbonStrip page ) => page.GetVisualDescendants()
            .OfType<Control>()
            .Where( control => IsCommand( control ) && control.IsEffectivelyVisible && !control.GetVisualAncestors().TakeWhile( ancestor => ancestor != page ).Any( IsCommand ) );

        static bool IsCommand( Visual control ) => control is Button or SplitButton or ComboBox or NumericUpDown or TextBox or Slider or ListBox;
    } );
}
