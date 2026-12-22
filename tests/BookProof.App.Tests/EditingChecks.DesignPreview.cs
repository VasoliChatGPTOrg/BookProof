using Avalonia.Automation;
using Avalonia.Media;
using Vipl.BookProof.Formatting.Localization;
using Pointer = Avalonia.Input.Pointer;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    [ AvaloniaFact( DisplayName = "Hovering or focusing a book design previews it in the editable pane and leaving, Escape, another card or closing the gallery restores it without a draft or history" ) ]
    public void DesignHoverPreview()
    {
        var studio = OpenDemoDesign();
        SelectRibbonPage( studio, StudioRibbonTab.Design );
        studio.UpdateLayout();
        var revision = Snapshot( studio.Session.Project.After! );
        var pane = studio.Views[ BookSide.Revision ];
        var pointer = new Pointer( Pointer.GetNextFreeId(), PointerType.Mouse, true );

        var original = Look();
        var cards = Inline();
        Assert.True( cards.Length >= 2, "The inline design gallery shows fewer than two designs" );
        var looks = new Dictionary<Button, string>();
        foreach ( var card in cards )
        {
            Hover( card, true );
            looks[ card ] = Look();
            Hover( card, false );
            Assert.True( Look() == original && Untouched(), "Leaving the card of " + AutomationProperties.GetName( card ) + " did not restore the pane" );
        }

        var distinct = looks.Where( pair => pair.Value != original ).Select( pair => pair.Key ).ToArray();
        Assert.True( distinct.Length >= 2 && looks[ distinct[ 0 ] ] != looks[ distinct[ 1 ] ], "Fewer than two designs change the pane while hovered" );

        // Moving quickly from one card to the next leaves only the last candidate, never a mixture of both.
        Hover( distinct[ 0 ], true );
        Hover( distinct[ 1 ], true );
        Hover( distinct[ 0 ], false );
        Assert.True( Look() == looks[ distinct[ 1 ] ], "A stale leave or the earlier candidate changed the newer preview" );
        Hover( distinct[ 1 ], false );
        Assert.True( Look() == original && Untouched(), "Rapid hovering left a preview, a draft or history" );

        // Keyboard focus previews as the pointer does; Escape and moving focus away both restore.
        Assert.True( PreviewsWhenFocused( distinct[ 0 ] ), "Focusing a card did not preview its design" );
        distinct[ 0 ].RaiseEvent( new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Escape
        } );
        Assert.True( Look() == original, "Escape did not restore the pane" );
        Assert.True( PreviewsWhenFocused( distinct[ 1 ] ), "Focusing the next card did not preview it" );
        studio.Ribbon.GetVisualDescendants().OfType<Button>().First( button => !button.Classes.Contains( "studio-design-card" ) && button is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Focusable: true } ).Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True( Look() == original && Untouched(), "Moving focus away did not restore the pane" );

        // The expanded gallery shows larger specimens and previews the same way; closing it restores the pane.
        var inlineHeight = cards[ 0 ].GetVisualDescendants().OfType<Viewbox>().First().Bounds.Height;
        var expand = studio.Ribbon.GetVisualDescendants().OfType<Button>().Single( button => button.Tag is Flyout && AutomationProperties.GetName( button ) == FormattingText.RibbonMoreThemes );
        var gallery = ( Flyout ) expand.Tag!;
        expand.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Button[] expanded = [ .. ( ( Control ) gallery.Content! ).GetVisualDescendants().OfType<Button>().Where( card => card.Classes.Contains( "studio-design-card" ) ) ];
        Assert.True( expanded.Length >= cards.Length && expanded.All( card => card.GetVisualDescendants().OfType<Viewbox>().First().Bounds.Height > inlineHeight ), "The expanded gallery does not show larger page specimens" );
        var candidate = expanded.First( card => AutomationProperties.GetName( card ) == AutomationProperties.GetName( distinct[ 0 ] ) );
        Hover( candidate, true );
        Assert.True( Look() == looks[ distinct[ 0 ] ], "A card of the expanded gallery did not preview its design" );
        gallery.Hide();
        Dispatcher.UIThread.RunJobs();
        Assert.True( Look() == original && Untouched(), "Closing the expanded gallery left the preview, a draft or history" );

        // A click commits the design as one undoable step.
        Hover( distinct[ 0 ], true );
        distinct[ 0 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        Assert.True( studio.CommandUnavailable( "undo" ) is null, "Choosing a design made no undoable step: " + studio.GlobalStatus.Text );
        Execute( studio, "undo" );
        Settle( studio );
        Assert.True( Preserved( studio.Session.Project.After!, revision ), "One undo did not restore the book before the design" );
        studio.CloseTestSession();
        return;

        void Hover( Button card, bool enter )
        {
            card.RaiseEvent( new PointerEventArgs( enter ? InputElement.PointerEnteredEvent : InputElement.PointerExitedEvent, card, pointer, studio, default, 0, new( RawInputModifiers.None, PointerUpdateKind.Other ), KeyModifiers.None ) );
            Dispatcher.UIThread.RunJobs();
        }

        bool PreviewsWhenFocused( Button card )
        {
            card.Focus();
            Dispatcher.UIThread.RunJobs();
            return Look() == looks[ card ];
        }

        string Look() => string.Join( "|",
            pane.VisibleDesignText().Select( text => $"{text.Display.FontFamily.Name}/{text.Display.FontSize:0.##}/{text.Display.FontWeight}/{text.Display.FontStyle}/{( text.Display.Foreground as ISolidColorBrush )?.Color}" ) )
                         + "#" + ( pane.DesignFlow!.Paper as ISolidColorBrush )?.Color;

        bool Untouched() => Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ) && studio.CommandUnavailable( "undo" ) is not null;

        Button[] Inline() => [ .. studio.Ribbon.GetVisualDescendants().OfType<Button>().Where( card => card.Classes.Contains( "studio-design-card" ) && card.IsEffectivelyVisible ) ];
    }
}
