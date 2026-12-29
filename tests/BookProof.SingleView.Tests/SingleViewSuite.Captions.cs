namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    /// <summary>German captions of the review and structure panes, which are longer than their panel on the desktop.</summary>
    private const string LongCaption = "Mit dem nächsten Dokument in der Lesereihenfolge zusammenführen";

    /// <summary>Gives the commands of a pane a long caption and checks that every line of it stays inside the button.</summary>
    internal void LongCaptions( string workspace )
    {
        TouchTest( 1480,
            960,
            false,
            ( view, _, studio ) =>
    {
        Wait( () => studio.ExecuteAsync( workspace ) );
        TextBlock[] captions = [];
        // The Structure pane reads the book in the background before it shows its commands.
        WaitForState( () =>
        {
            Settle( view );
            captions = PaneCaptions();
            return captions.Length > 0;
        }, () => workspace + " shows no command in a pane" );
        foreach ( var caption in captions )
        {
            caption.Text = LongCaption;
        }

        Settle( view );
        Assert.All( captions,
            caption =>
        {
            var button = caption.FindAncestorOfType<Button>()!;
            Assert.True( caption.TextLayout.TextLines.All( line => line.Width <= caption.Bounds.Width + 1 ) && OnScreen( button ).Inflate( 1 ).Contains( OnScreen( caption ) ),
                "The caption of " + button.Tag + " is cut: " + caption.Bounds + " in " + button.Bounds );
            Assert.True( button.FindAncestorOfType<Panel>()!.Bounds.Width + 1 >= button.Bounds.Width, button.Tag + " is wider than its pane" );
        } );
        return;

        TextBlock[] PaneCaptions() =>
        [
            .. studio.GetVisualDescendants()
                .OfType<Button>()
                .Where( button => button.IsEffectivelyVisible && button.Classes.Contains( StudioClasses.Command ) && button.GetVisualAncestors().OfType<Panel>().Any( panel => panel.Classes.Contains( StudioClasses.DialogForm ) || panel.Classes.Contains( StudioClasses.WrapRow ) ) )
                .SelectMany( button => button.GetVisualDescendants().OfType<TextBlock>().Where( text => text is { IsVisible: true, Text.Length: > 1 } ) )
        ];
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
            ( _, _, studio ) =>
    {
        var search = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( StudioClasses.CommandSearch ) );
        Assert.Contains( StudioClasses.Compact, search.Classes );
        var glyph = Assert.IsType<Panel>( search.Content, exactMatch: false ).Children[ 0 ];
        Assert.True( search.Bounds.Width >= glyph.Bounds.Width && OnScreen( search ).Contains( OnScreen( glyph ) ),
            $"The icon at {OnScreen( glyph )} leaves the button at {OnScreen( search )}" );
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

        // The window writes the position of the caret itself once the source view has settled, and in some runs it did so after this text
        // was set, here and on the GitHub runner (server run 2696): the check then measured the short text of the window. The long text is
        // set again until it stays.
        const string longPosition = "XHTML · UTF-8 beim Anwenden · Quelltext in Zeile und Spalte 1:443";
        for ( var attempt = 0; attempt < 5 && source.Text != longPosition; attempt ++ )
        {
            source.Text = longPosition;
            Settle( view );
        }

        Assert.True( source.Text == longPosition, "The window replaced the long position: " + source.Text );
        var location = source.FindAncestorOfType<Grid>()!;
        Assert.All( location.Children.Where( child => child.IsVisible ),
            child => Assert.True( OnScreen( location ).Inflate( 1 ).Contains( OnScreen( child ) ), $"{child} at {OnScreen( child )} leaves {OnScreen( location )}" ) );
        Assert.True( source.TextLayout.TextLines[ 0 ].HasCollapsed, "The position does not say that it is shortened" );
    } );
    }
}
