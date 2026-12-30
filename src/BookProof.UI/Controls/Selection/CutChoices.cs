using Avalonia.Input;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// A narrow field can cut the value that it shows, which is common in languages with long words (#521). The pointer over it then shows the
/// whole value, unless the field explains itself with a tip of its own.
/// </summary>
public static class CutChoices
{
    /// <summary>Applies to every choice of the application. The application calls this once when it starts.</summary>
    public static void ShowWhole() => InputElement.PointerEnteredEvent.AddClassHandler<ComboBox>( ( choice, _ ) =>
    {
        if ( ToolTip.GetTip( choice ) is not ( null or WholeValue ) )
            return;
        var cut = choice.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault( shown => shown.IsEffectivelyVisible && shown.TextLayout.TextLines.Any( line => line.HasCollapsed ) );
        ToolTip.SetTip( choice, cut is { Text: { } text } ? new WholeValue( text ) : null );
    } );

    /// <summary>A tip of this class, so that it can be told from that of the field.</summary>
    private sealed record WholeValue( string Text )
    {
        public override string ToString() => Text;
    }
}
