using AngleSharp.Dom;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private RibbonTabHeader TabHeader => field ??= new( Ribbon,
        _ribbon.DocumentTitle,
        _ribbon.Save,
        () => ClientSize.Width > 0 ? ClientSize.Width : Width,
        () => ActiveWorkspace,
        tab => CustomTabs.Contains( tab ),
        SelectRibbonTab,
        RevealRibbon );

    private void RevealRibbon()
    {
        if ( State.RibbonCollapsed )
        {
            RibbonInput.PeekRibbon( true );
        }
    }

    private void ConfigureRibbonTitleBar()
    {
        if ( !App.DrawsWindowChrome )
            return;
        WindowDecorations = WindowDecorations.BorderOnly;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = StudioLayout.Number( "Ribbon.TabHeight" );
    }

    private void AddWindowButtons( Panel actions )
    {
        if ( !App.DrawsWindowChrome )
            return;
        WindowDecorationProperties.SetElementRole( _ribbon.DocumentTitle, WindowDecorationsElementRole.TitleBar );
        _ribbon.DocumentTitle.Background = Brushes.Transparent;
        foreach ( var ( label, glyph, role ) in new[]
        {
            ( UiText.WindowMinimize, "−", WindowDecorationsElementRole.MinimizeButton ),
            ( UiText.WindowMaximizeRestore, "□", WindowDecorationsElementRole.MaximizeButton ),
            ( UiText.WindowClose, "×", WindowDecorationsElementRole.CloseButton )
        } )
        {
            var button = new Button
            {
                Content = glyph,
                Width = StudioLayout.Number( "Ribbon.CaptionWidth" ),
                Classes = { StudioClasses.Command }
            };
            Describe( button, label );
            WindowDecorationProperties.SetElementRole( button, role );
            button.Click += ( _, _ ) =>
            {
                if ( role == WindowDecorationsElementRole.CloseButton )
                {
                    Close();
                }
                else
                {
                    WindowState = role == WindowDecorationsElementRole.MinimizeButton ? WindowState.Minimized :
                        WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                }
            };
            actions.Children.Add( button );
        }
    }

    /// <summary>The caret or the selection in the valid XHTML source on show, with the model of its text.</summary>
    private ( DesignDocument Model, DocumentSelection Range )? SelectedContent()
    {
        if ( ActiveBuffer is not { Error: null } buffer || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null )
            return null;
        var view = State.ViewInUse( buffer.Side, buffer.Path );
        var range = view.Selection ?? ( view.Position is { } caret ? new DocumentSelection( caret, caret ) : null );
        return range is null ? null : ( Linked.SourceLocationModel( buffer ), range );
    }

    private IElement? RibbonElement()
    {
        if ( PdfFocused || SelectedContent() is not var ( model, range ) )
            return null;
        var position = range.Active;
        return SourceOffsetOf( model, position ) is { } value ? model.ElementAtSourceOffset( value ) :
            position.BlockIndex is { } index and >= 0 && index < model.Blocks.Count ? model.Blocks[ index ] : null;
    }

    private static int? SourceOffsetOf( DesignDocument model, DocumentLocation position ) => position.SourceOffset ?? model.SourceOffsetAtLocation( position );

    private void UpdateRibbonContext( IElement? selected )
    {
        TabHeader.UpdateContext( selected, !PdfFocused && ActiveBuffer is not null && Selections.UsesCode );
        UpdateRibbonAvailability();
    }
}
