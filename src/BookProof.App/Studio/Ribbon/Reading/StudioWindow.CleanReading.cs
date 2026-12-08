using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

/// <summary>
/// Clean screen for reading (#434): the book alone, without the ribbon, panels, tools, document tabs, pane headers or status bar. Moving the pointer to the
/// top edge reveals the ribbon until the pointer leaves it again, and Escape or the same command restores the workspace as it
/// was. Nothing about the book, the drafts or the reading position changes.
/// </summary>
public sealed partial class StudioWindow
{
    private const string CleanReadingCommand = "reading-clean";

    /// <summary>The height of the band at the window's top edge that reveals the ribbon in clean screen.</summary>
    private const double CleanRevealBand = 6;

    /// <summary>Whether clean screen maximized the editor itself, so leaving it restores the panels it hid.</summary>
    private bool _cleanMaximized;

    internal bool CleanReading { get; private set; }

    internal bool CleanRibbonRevealed => CleanReading && Ribbon.IsVisible;

    private void RegisterCleanReading()
    {
        _commandRouter.Register( CleanReadingCommand, () => ShowCleanReading( !CleanReading ) );
        AddHandler( KeyDownEvent,
            ( _, e ) =>
            {
                if ( e.Key != Key.Escape || !CleanReading )
                    return;
                ShowCleanReading( false );
                e.Handled = true;
            },
            RoutingStrategies.Tunnel,
            true );
        AddHandler( PointerMovedEvent, ( _, e ) => RevealCleanRibbon( e.GetPosition( this ).Y ), RoutingStrategies.Tunnel, true );
    }

    private void ShowCleanReading( bool clean )
    {
        if ( clean == CleanReading )
            return;
        CleanReading = clean;
        if ( clean && !EditorMaximized || !clean && _cleanMaximized )
        {
            _cleanMaximized = clean;
            ToggleEditorMaximized();
        }

        // In clean screen the ribbon floats over the top of the book when revealed, so the reading text does not move.
        Grid.SetRow( Ribbon, clean ? 1 : 0 );
        CollapseRow( Shell.RowDefinitions[ 0 ], clean );
        Ribbon.IsVisible = !clean;
        _status.Root.IsVisible = !clean;
        DocumentTabs.IsVisible = !clean;
        CollapseRow( ( ( Grid ) DocumentHost.Content! ).RowDefinitions[ 0 ], clean );
        Classes.Set( StudioClasses.CleanReading, clean );
        ShowCommandToggle( CleanReadingCommand, clean );
        GlobalStatus.Text = clean ? UiText.CleanReadingShown : UiText.CleanReadingHidden;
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
        if ( !CleanReading )
            return;
        var reveal = y <= CleanRevealBand || Ribbon.IsVisible && y <= Ribbon.Bounds.Bottom;
        if ( reveal != Ribbon.IsVisible )
        {
            Ribbon.IsVisible = reveal;
        }
    }
}
