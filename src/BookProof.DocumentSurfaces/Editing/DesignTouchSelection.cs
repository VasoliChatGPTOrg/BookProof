using Avalonia.Input;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Selects text that Design shows without an editor (#573): the original, and a paragraph whose markup only Code can change. The text control would
/// start a selection where a finger comes to scroll.
/// </summary>
internal sealed class DesignTouchSelection : TouchSelection
{
    private readonly SelectableTextBlock _display;

    internal DesignTouchSelection( SelectableTextBlock display ) : base( display, display )
    {
        _display = display;
        display.PropertyChanged += ( _, e ) =>
        {
            if ( e.Property == SelectableTextBlock.SelectionStartProperty || e.Property == SelectableTextBlock.SelectionEndProperty )
            {
                Follow();
            }
        };
    }

    /// <summary>Takes the press that made the text need a touch selection.</summary>
    internal void Begin( PointerPressedEventArgs e ) => Notice( e );

    protected override ( int Start, int End ) Selected =>
        ( Math.Min( _display.SelectionStart, _display.SelectionEnd ), Math.Max( _display.SelectionStart, _display.SelectionEnd ) );

    protected override bool HasCaret => false;

    private Vector Inset => new( _display.Padding.Left, _display.Padding.Top );

    protected override void SelectRange( int anchor, int active )
    {
        _display.SetCurrentValue( SelectableTextBlock.SelectionStartProperty, anchor );
        _display.SetCurrentValue( SelectableTextBlock.SelectionEndProperty, active );
        _display.BringIntoView( CaretAt( active ) );
    }

    protected override int? OffsetAt( Point point ) => _display.TextLayout.HitTestPoint( point - Inset ).TextPosition;

    protected override ( int Start, int End )? WordAt( Point point )
    {
        var held = _display.TextLayout.HitTestPoint( point - Inset ).CharacterHit.FirstCharacterIndex;
        return TextProjection.Tokenize( _display.Inlines?.Text ?? _display.Text ?? "", new() ).Find( token => held >= token.Start && held < token.End ) is { } word
            ? ( word.Start, word.End ) : null;
    }

    protected override Rect CaretAt( int offset ) => _display.TextLayout.HitTestTextPosition( offset ).Translate( Inset );
}
