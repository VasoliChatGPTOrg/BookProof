using Vipl.BookProof.App;
using Vipl.BookProof.App.Tests;
using Vipl.BookProof.UI.Themes;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    /// <summary>German captions of the review and structure panes, which are longer than their panel on the desktop.</summary>
    private const string LongCaption = "Mit dem nächsten Dokument in der Lesereihenfolge zusammenführen";

    /// <summary>Gives the commands of a pane a long caption and checks that every line of it stays inside the button.</summary>
    internal void LongCaptions( string workspace )
    {
        TouchTest( 1024,
            768,
            false,
            ( view, _, studio ) =>
    {
        Wait( () => studio.ExecuteAsync( workspace ) );
        Settle( view );
        var captions = studio.GetVisualDescendants().OfType<Button>()
            .Where( button => button.IsEffectivelyVisible && button.Classes.Contains( StudioClasses.Command ) && button.GetVisualAncestors().OfType<Panel>().Any( panel => panel.Classes.Contains( StudioClasses.DialogForm ) || panel.Classes.Contains( StudioClasses.WrapRow ) ) )
            .SelectMany( button => button.GetVisualDescendants().OfType<TextBlock>().Where( text => text is { IsVisible: true, Text.Length: > 1 } ) )
            .ToArray();
        Assert.NotEmpty( captions );
        foreach ( var caption in captions )
        {
            caption.Text = LongCaption;
        }

        Settle( view );
        Assert.All( captions, caption =>
        {
            var button = caption.FindAncestorOfType<Button>()!;
            Assert.True( caption.TextLayout.TextLines.All( line => line.Width <= caption.Bounds.Width + 1 ) && OnScreen( button ).Inflate( 1 ).Contains( OnScreen( caption ) ), "The caption of " + button.Tag + " is cut: " + caption.Bounds + " in " + button.Bounds );
            Assert.True( button.FindAncestorOfType<Panel>()!.Bounds.Width + 1 >= button.Bounds.Width, button.Tag + " is wider than its pane" );
        } );
    } );
    }

    /// <summary>Checks that a small screen reaches each field and command of the replacement.</summary>
    internal void ReplaceOnSmallScreen( int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        foreach ( var command in new[] { "mode-edit", "view-code", "source-replace" } )
        {
            Wait( () => studio.ExecuteAsync( command ) );
            Settle( view );
        }

        var tools = studio.GetVisualDescendants().OfType<Expander>().Single( expander => expander.Name == "StudioReplacementTools" );
        var scroll = tools.FindAncestorOfType<ScrollViewer>()!;
        foreach ( var control in tools.GetVisualDescendants().OfType<Control>().Where( control => control is Button or TextBox && control is { IsEffectivelyVisible: true, TemplatedParent: null } ).ToArray() )
        {
            control.BringIntoView();
            Settle( view );
            Assert.True( OnScreen( scroll ).Inflate( TargetTolerance ).Contains( OnScreen( control ) ), $"{control.Name} at {OnScreen( control )} does not come into {OnScreen( scroll )}" );
        }
    } );
    }

    /// <summary>Checks that the header of a narrow desktop window shows its search command whole.</summary>
    internal void NarrowHeaderSearch()
    {
        TouchTest( 1024,
            768,
            false,
            ( view, _, studio ) =>
    {
        var search = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( StudioClasses.CommandSearch ) );
        Assert.Contains( StudioClasses.Compact, search.Classes );
        var glyph = search.GetVisualDescendants().OfType<Control>().First( control => control.Classes.Contains( StudioClasses.Glyph ) );
        Assert.True( search.Bounds.Width >= glyph.Bounds.Width && OnScreen( search ).Contains( OnScreen( glyph ) ), $"The icon at {OnScreen( glyph )} leaves the button at {OnScreen( search )}" );
        Assert.Empty( GuiCaptureReport.Faults( view ).Where( fault => fault.Contains( "Search", StringComparison.OrdinalIgnoreCase ) ) );
    } );
    }

    /// <summary>Checks that long texts about the document leave the choice of the synchronization in the status bar.</summary>
    internal void StatusBarKeepsSynchronization()
    {
        TouchTest( 390,
            844,
            true,
            ( view, _, studio ) =>
    {
        foreach ( var command in new[] { "mode-edit", "view-code" } )
        {
            Wait( () => studio.ExecuteAsync( command ) );
            Settle( view );
        }

        var source = studio.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Name == "StudioSourcePosition" );
        source.Text = "XHTML · UTF-8 beim Anwenden · Quelltext in Zeile und Spalte 1:443";
        Settle( view );
        var location = source.FindAncestorOfType<Grid>()!;
        Assert.All( location.Children.Where( child => child.IsVisible ), child => Assert.True( OnScreen( location ).Inflate( 1 ).Contains( OnScreen( child ) ), $"{child} at {OnScreen( child )} leaves {OnScreen( location )}" ) );
        Assert.True( source.TextLayout.TextLines[ 0 ].HasCollapsed, "The position does not say that it is shortened" );
    } );
    }
}
