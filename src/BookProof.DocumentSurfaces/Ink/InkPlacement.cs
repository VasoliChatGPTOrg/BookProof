namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Where ink stands on a page (#439). Ink on text belongs to the words nearest to it, so it moves and grows with them when the text wraps elsewhere or is set in
/// another size. Ink on a picture takes the picture's box.
/// </summary>
internal static class InkPlacement
{
    /// <summary>A line drawn under words belongs to these words, so they are looked for this share of the font size above the middle of the ink.</summary>
    private const double WordsAbove = 1 / 3d;

    /// <summary>The control that holds the text or the picture now, or null while the paragraph is not built.</summary>
    public static Control? Shown( Control host )
    {
        var shown = host is DeferredDesignParagraph deferred ? deferred.Child : host;
        return EditableDesignParagraph.DisplayOf( shown ) ?? shown;
    }

    /// <summary>The place in the text of ink whose middle is given in the coordinates of the control; none on a picture.</summary>
    public static InkPlace? PlaceIn( Control shown, Point middle )
    {
        if ( shown is not SelectableTextBlock text )
            return null;
        var ( size, box ) = ( text.FontSize, text.Bounds.Size );
        var offset = DesignTextSelection.CharacterAt( text, middle.WithY( middle.Y - WordsAbove * size ) );
        var edge = middle.X switch
        {
            < 0 => InkEdge.Left,
            var x when x > box.Width => InkEdge.Right,
            _ => InkEdge.Text
        };
        var anchor = Anchor( text, offset, edge );
        return new( offset, edge, anchor.X / size, anchor.Y / size, box.Width / size, box.Height / size );
    }

    /// <summary>The box that the points of a stroke are fractions of, on the page as it is laid out now; null while the page does not show it.</summary>
    public static Rect? BoxOn( Visual page, Control host, InkPlace? place )
    {
        if ( Shown( host ) is not { } shown )
            return null;
        var box = shown is SelectableTextBlock text && place is not null ? BoxIn( text, place ) : new( shown.Bounds.Size );
        return box is { Width: > 0, Height: > 0 } && shown.TranslatePoint( box.TopLeft, page ) is { } start && shown.TranslatePoint( box.BottomRight, page ) is { } end
            ? new( start, end )
            : null;
    }

    /// <summary>The box of ink that has a place in the text, in the coordinates of the text.</summary>
    private static Rect BoxIn( SelectableTextBlock text, InkPlace place )
    {
        var ( size, anchor ) = ( text.FontSize, Anchor( text, place.TextOffset, place.Edge ) );
        return new( anchor.X - place.X * size, anchor.Y - place.Y * size, place.Width * size, place.Height * size );
    }

    /// <summary>The start of a character on its baseline, or the edge of the block at the height of that baseline.</summary>
    private static Point Anchor( SelectableTextBlock text, int offset, InkEdge edge )
    {
        var layout = text.TextLayout;
        var index = DesignTextSelection.CharacterOffset( text, offset );
        var character = layout.HitTestTextPosition( index );
        var baseline = layout.TextLines[ layout.GetLineIndexFromCharacterIndex( index, false ) ].Baseline;
        var x = edge switch
        {
            InkEdge.Left => 0,
            InkEdge.Right => text.Bounds.Width,
            _ => text.Padding.Left + character.X
        };
        return new( x, text.Padding.Top + character.Y + baseline );
    }
}
