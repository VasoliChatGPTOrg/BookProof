using Avalonia.Controls.Presenters;

namespace Vipl.BookProof.App.Documents.Guides;

/// <summary>A noninteractive overlay over the native presenter, including its current IME composition.</summary>
internal sealed partial class DesignEditorGuides : Control
{
    [ StyledProperty( typeof( DesignTextBlock ) ) ]
    public partial TextGuideOptions? Guides { get; set; }

    [ StyledProperty ]
    public partial TextPresenter? Presenter { get; set; }

    internal int MarksDrawn { get; private set; }

    private TextPresenter? _observed;

    static DesignEditorGuides() => AffectsRender<DesignEditorGuides>( GuidesProperty, PresenterProperty );

    protected override void OnAttachedToVisualTree( VisualTreeAttachmentEventArgs e )
    {
        base.OnAttachedToVisualTree( e );
        Observe( Presenter );
    }

    protected override void OnDetachedFromVisualTree( VisualTreeAttachmentEventArgs e )
    {
        Observe( null );
        base.OnDetachedFromVisualTree( e );
    }

    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == PresenterProperty && VisualRoot is not null )
        {
            Observe( Presenter );
        }
    }

    private void Observe( TextPresenter? presenter )
    {
        if ( _observed is not null )
        {
            _observed.PropertyChanged -= PresenterChanged;
            _observed.LayoutUpdated -= PresenterLayout;
        }
        _observed = presenter;
        if ( _observed is not null )
        {
            _observed.PropertyChanged += PresenterChanged;
            _observed.LayoutUpdated += PresenterLayout;
        }
        InvalidateVisual();
    }

    private void PresenterChanged( object? sender, AvaloniaPropertyChangedEventArgs args ) => InvalidateVisual();

    private void PresenterLayout( object? sender, EventArgs args ) => InvalidateVisual();

    public override void Render( DrawingContext context )
    {
        MarksDrawn = 0;
        if ( Presenter is not { } presenter || Guides is null || presenter.TranslatePoint( default, this ) is not { } origin )
            return;
        var text = presenter.Text ?? "";
        if ( presenter.PreeditText is { Length: > 0 } preedit )
        {
            text = text.Insert( Math.Clamp( presenter.CaretIndex, 0, text.Length ), preedit );
        }
        MarksDrawn = TextGuidePainter.Draw( context, this, presenter.TextLayout, text, origin, presenter.FontSize, Guides );
    }
}
