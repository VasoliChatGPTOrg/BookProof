using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.Reading;

/// <summary>The live controls of the current workspace. Ribbon and document hosts can be replaced after startup.</summary>
public sealed record ReadingChrome( Grid Shell, Control Ribbon, Control Status, Control Tabs, ContentControl DocumentHost );

/// <summary>
/// Clean screen for reading (#434): the book alone, without the ribbon, panels, tools, document tabs, pane headers or status bar. Moving the pointer to the
/// top edge reveals the ribbon until the pointer leaves it again, and Escape or the same command restores the workspace as it
/// was. The page keys turn the screens wherever the focus is. Nothing about the book, the drafts or the reading position changes.
/// </summary>
public sealed class CleanReadingView( Control root, Func<ReadingChrome> chrome, Func<Control> createBar, Func<bool> maximized, Action toggleMaximized,
    Action<string> run, Action<bool, string> changed )
{
    /// <summary>The height of the band at the window's top edge that reveals the ribbon in clean screen.</summary>
    private const double CleanRevealBand = 6;

    /// <summary>The bar in the corner of the screen, which is made when the clean screen is first shown.</summary>
    private readonly Lazy<Control> _bar = new( createBar );

    /// <summary>Whether clean screen maximized the editor itself, so leaving it restores the panels it hid.</summary>
    private bool _cleanMaximized;

    public bool Active { get; private set; }

    public bool RibbonRevealed => Active && chrome().Ribbon.IsVisible;

    public void Attach()
    {
        // An Escape that closed what stood in front of the book, such as the dictionary, does not leave the clean screen as well.
        root.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) =>
            {
                switch ( e.Key )
                {
                    case Key.Escape when Active:
                        Show( false );
                        break;
                    case Key.PageUp or Key.PageDown when Active && e.KeyModifiers == KeyModifiers.None && IsForBook( e.Source ):
                        run( e.Key == Key.PageUp ? ReadingNavigationCommands.ScreenBack : ReadingNavigationCommands.ScreenForward );
                        break;
                    default:
                        return;
                }

                e.Handled = true;
            },
            RoutingStrategies.Tunnel );
        root.AddHandler( InputElement.PointerMovedEvent, ( _, e ) => RevealCleanRibbon( e.GetPosition( root ).Y ), RoutingStrategies.Tunnel, true );
    }

    /// <summary>Whether a key is meant for the pages: nothing has the focus, or a paragraph or the bar has it, but not Code or what stands in front of the book.</summary>
    private bool IsForBook( object? focused ) => ReferenceEquals( focused, root ) ||
        focused is Visual visual && ( _bar.Value.IsVisualAncestorOf( visual ) || visual.FindAncestorOfType<DocumentFlowPanel>( true ) is not null );

    public void Show( bool clean )
    {
        if ( clean == Active )
            return;
        Active = clean;
        // The reader may already have restored the panels from the revealed ribbon.
        var toggle = clean ? !maximized() : _cleanMaximized && maximized();
        _cleanMaximized = clean && toggle;
        if ( toggle )
        {
            toggleMaximized();
        }

        // In clean screen the ribbon floats over the top of the book when revealed, so the reading text does not move.
        var view = chrome();
        Grid.SetRow( view.Ribbon, clean ? 1 : 0 );
        CollapseRow( view.Shell.RowDefinitions[ 0 ], clean );
        view.Ribbon.IsVisible = !clean;
        view.Status.IsVisible = !clean;
        view.Tabs.IsVisible = !clean;
        CollapseRow( ( ( Grid ) view.DocumentHost.Content! ).RowDefinitions[ 0 ], clean );
        if ( clean )
        {
            view.Shell.Children.Add( _bar.Value );
        }
        else
        {
            view.Shell.Children.Remove( _bar.Value );
        }

        root.Classes.Set( StudioClasses.CleanReading, clean );
        changed( clean, clean ? ReadingText.CleanReadingShown : ReadingText.CleanReadingHidden );
    }

    private readonly Dictionary<RowDefinition, GridLength> _cleanRows = [];

    /// <summary>Clean screen closes a chrome row and later gives it back the height it had.</summary>
    private void CollapseRow( RowDefinition row, bool clean )
    {
        if ( clean )
        {
            _cleanRows[ row ] = row.Height;
            row.Height = new GridLength( 0 );
        }
        else if ( _cleanRows.Remove( row, out var height ) )
        {
            row.Height = height;
        }
    }

    /// <summary>The ribbon shows while the pointer is at the top edge or over the revealed ribbon, and hides when it moves away.</summary>
    private void RevealCleanRibbon( double y )
    {
        if ( !Active )
            return;
        var ribbon = chrome().Ribbon;
        var reveal = y <= CleanRevealBand || ribbon.IsVisible && y <= ribbon.Bounds.Bottom;
        if ( reveal != ribbon.IsVisible )
        {
            ribbon.IsVisible = reveal;
        }
    }
}
