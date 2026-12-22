using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    [ AvaloniaFact( DisplayName = "Text color, highlight, line spacing, right alignment, heading and settings menus and Cut and Copy act on the selection" ) ]
    public void TextCommandsActOnSelection()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Formats</title></head><body><p id='a'>Alpha beta gamma</p><p id='b'>Second paragraph</p></body></html>";
        var studio = OpenRevisionSource( source );
        Execute( studio, "view-design" );
        SelectDesignText( studio, "a", "Alpha ".Length, "Alpha beta".Length );
        Execute( studio, "text-color:#8b0000" );
        Execute( studio, "highlight:#fff59d" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( RunColor( run => run.Foreground ) == Color.Parse( "#8b0000" ) && RunColor( run => run.Background ) == Color.Parse( "#fff59d" ),
            "The selected text was not colored and highlighted: " + studio.GlobalStatus.Text );

        Execute( studio, "color-default" );
        Assert.True( RunColor( run => run.Foreground ) != Color.Parse( "#8b0000" ) );
        Assert.True( RunColor( run => run.Background ) == Color.Parse( "#fff59d" ) );
        Execute( studio, "undo" );
        Assert.True( RunColor( run => run.Foreground ) == Color.Parse( "#8b0000" ) );

        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.SelectParagraph( buffer, 1 );
        Execute( studio, "line-spacing:2", "align-right" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Find<TextBlock>( studio, "StudioParagraphSpacing" ).Text == "2" && Find<TextBlock>( studio, "StudioParagraphAlignment" ).Text == "right",
            "Line spacing or right alignment was not applied: " + studio.GlobalStatus.Text );

        foreach ( var menu in new[]
        {
            "heading", "settings", "text-color", "highlight", "line-spacing"
        } )
        {
            Execute( studio, menu );
            var opened = studio.Commands[ menu ].OfType<Button>().Select( button => button.ContextMenu ).FirstOrDefault( context => context?.IsOpen == true );
            Assert.True( opened is { ItemCount: > 1 }, $"The {menu} command did not open its menu" );
            opened!.Close();
        }
        Execute( studio, "paragraph-tag:h3" );
        Assert.True( Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "h3", "The heading menu's tag command did not retag the paragraph" );

        var editor = FocusRevisionCode( studio );
        var second = editor.Text.IndexOf( "Second", StringComparison.Ordinal );
        editor.Select( second, "Second".Length );
        // #646: a real source selection must re-enable both commands after the empty workspace refused them.
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.Commands[ "copy" ].All( control => control.IsEnabled ) && studio.Commands[ "cut" ].All( control => control.IsEnabled ) );
        Execute( studio, "copy" );
        Assert.True( studio.GlobalStatus.Text == UiText.SelectionCopied && editor.Text.Contains( "Second paragraph", StringComparison.Ordinal ), "Copy changed the source or gave no confirmation" );
        Execute( studio, "cut" );
        Assert.True( studio.GlobalStatus.Text == UiText.SelectionCut && !editor.Text.Contains( "Second paragraph", StringComparison.Ordinal ), "Cut did not remove the selected text" );
        editor.Select( 0, 0 );
        Execute( studio, "copy" );
        Assert.True( studio.GlobalStatus.Text == UiText.SelectTextToCopyOrCut, "Copy without selected text gave no reason" );
        return;
        Color? RunColor( Func<Run, IBrush?> brush ) => brush( SelectDesignText( studio, "a", "Alpha ".Length, "Alpha beta".Length ).Display.Inlines!.OfType<Run>().Single( run => run.Text == "beta" ) ) is ISolidColorBrush solid ? solid.Color : null;
    }
}
