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
        App.DrawsWindowChrome,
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

    private IElement? RibbonElement()
    {
        if ( PdfFocused || ActiveBuffer is not { Error: null } buffer || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null )
            return null;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var position = view.Selection?.Active ?? view.Position;
        if ( position is null )
            return null;
        var model = Linked.SourceLocationModel( buffer );
        var offset = position.SourceOffset ?? model.SourceOffsetAtLocation( position );
        return offset is { } value ? model.ElementAtSourceOffset( value ) :
            position.BlockIndex is { } index and >= 0 && index < model.Blocks.Count ? model.Blocks[ index ] : null;
    }

    private bool RibbonElementIsInside( string tag )
    {
        for ( var element = RibbonElement(); element is not null; element = element.ParentElement )
        {
            if ( element.LocalName == tag )
                return true;
        }
        return false;
    }

    private void UpdateRibbonContext( IElement? selected )
    {
        TabHeader.UpdateContext( selected, !PdfFocused && ActiveBuffer is not null && Selections.UsesCode );
        UpdateRibbonAvailability();
    }
}
