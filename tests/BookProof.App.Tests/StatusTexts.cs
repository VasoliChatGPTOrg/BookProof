namespace Vipl.BookProof.App.Tests;

/// <summary>The texts of the status bar with the places that they take in the window. The desktop and the single view check them (#61, #573).</summary>
internal static class StatusTexts
{
    private const double Tolerance = 1;

    /// <summary>Checks that no two texts share a place, that all stay inside the window and that the named ones are not trimmed.</summary>
    internal static void Check( Visual window, Visual bar, string state, params ReadOnlySpan<TextBlock> whole )
    {
        var texts = bar.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where( text => text is { IsEffectivelyVisible: true, Text.Length: > 0, Bounds: { Width: > 1, Height: > 1 } } )
            .Select( text => ( text.Text, Bounds: new Rect( text.TranslatePoint( default, window )!.Value, text.Bounds.Size ) ) )
            .ToArray();
        var faults = texts
            .SelectMany( ( first, index ) => texts
                .Skip( index + 1 )
                .Where( second => first.Bounds.Intersect( second.Bounds ) is { Width: > Tolerance, Height: > Tolerance } )
                .Select( second => $"{first.Text} lies over {second.Text}" ) )
            .Concat( texts.Where( text => text.Bounds.Left < - Tolerance || text.Bounds.Right > window.Bounds.Width + Tolerance ).Select( text => $"{text.Text} runs past the edge at {text.Bounds}" ) )
            .ToList();
        foreach ( var text in whole )
        {
            if ( !text.IsEffectivelyVisible || text.Bounds.Width + Tolerance < text.TextLayout.WidthIncludingTrailingWhitespace )
            {
                faults.Add( $"{text.Text} is cut to {text.Bounds.Width}" );
            }
        }

        Assert.True( texts.Length > 0 && faults.Count == 0, state + ": " + string.Join( "; ", faults ) );
    }
}
