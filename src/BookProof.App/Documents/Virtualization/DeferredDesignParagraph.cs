using Vipl.BookProof.App.Shell.Geometry;

namespace Vipl.BookProof.App.Documents.Virtualization;

/// <summary>Retains a paragraph's measured space while its editing controls are outside the viewport.</summary>
internal sealed class DeferredDesignParagraph( int textLength, double zoom, Func<Control> create ) : Decorator
{
    private const double AverageCharacterWidth = .5;
    private double _measuredWidth = double.NaN;
    private double _measuredHeight;

    internal Control Realize()
    {
        Child ??= create();
        return Child;
    }

    internal bool Retire()
    {
        if ( Child is null || IsKeyboardFocusWithin )
            return false;
        Child.IsEnabled = false;
        Child = null;
        return true;
    }

    protected override Size MeasureOverride( Size availableSize )
    {
        if ( Child is not null )
        {
            var size = base.MeasureOverride( availableSize );
            _measuredWidth = availableSize.Width;
            _measuredHeight = size.Height;
            return size;
        }
        var width = double.IsFinite( availableSize.Width ) ? availableSize.Width : 1;
        if ( LayoutValue.Unchanged( _measuredWidth, availableSize.Width ) )
            return new( width, _measuredHeight );
        var fontSize = StylePresentation.DefaultFontSize * zoom;
        var charactersPerLine = Math.Max( 1, width / ( fontSize * AverageCharacterWidth ) );
        var lines = Math.Max( 1, Math.Ceiling( textLength / charactersPerLine ) );
        return new( width, lines * StylePresentation.LineHeight( null, fontSize ) );
    }
}
