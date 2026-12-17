using Avalonia.Controls;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.View.TestFixtures;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing.Tests;

internal sealed partial class SourceEditingSuite
{
    private async Task ViewChecks()
    {
        var initialSession = await CodeSession();
        var nextSession = await CodeSession();
        ViewTestHost.Start( new SourceEditingModule().CreateStyles );

        // #654 and #647. Keep the original Studio dock check and exercise draft ownership without a window.
        await Test( "The source tool detaches the previous draft and follows the replacement session",
            () =>
        {
            var session = initialSession;
            var original = session.Open( BookSide.Revision, Path );
            var panel = new SourceToolPanel( () => session, _ => null );
            panel.Show( original );
            var saved = original.Draft;
            session = nextSession;
            var replacement = session.Open( BookSide.Revision, Path );
            panel.Show( replacement );
            panel.Editor.Text = "<p>unfinished";
            Check( original.Draft == saved && replacement.Draft == panel.Editor.Text );
            panel.Show( null );
            Check( panel.Editor.IsReadOnly && panel.Editor.Text.Length == 0 );
            return Task.CompletedTask;
        } );

        // #654 and #667: GuiSuite.AttributeChecks keeps Studio integration. These original dialog assertions run with SourceEditing.
        await Test( "The attributes dialog edits, removes and adds attributes and yields the written attributes when unchanged",
            () =>
        {
            // #649: The dialog must find its sizing resources even when Studio is absent.
            Check( StudioLayout.Number( "SourceTagDialog.Width" ) > 0 );
            var target = new AttributeTarget( "book.xhtml", 0, "p", [ new( "id", "first" ), new( "class", "body-text" ) ] );
            using var view = new AttributesDialog( new( target, [ "id", "class", "title", "lang" ] ) );
            var dialog = ViewTestHost.Show( view, view.Names );
            Check( view.Candidate().SequenceEqual( target.Attributes ) && dialog.FindControl<TextBox>( "AttributeValue0" ) is { Text: "first" }
                && dialog.FindControl<ComboBox>( "AttributeNewName" )!.ItemsSource!.Cast<string>().SequenceEqual( new[] { "lang", "title" } ),
                "The dialog did not show the written attributes and the permitted additions" );
            dialog.FindControl<TextBox>( "AttributeValue0" )!.Text = "second";
            dialog.FindControl<CheckBox>( "AttributeRemove1" )!.IsChecked = true;
            dialog.FindControl<ComboBox>( "AttributeNewName" )!.SelectedItem = "title";
            dialog.FindControl<TextBox>( "AttributeNewValue" )!.Text = "Opening";
            Check( view.Candidate().SequenceEqual( new ElementAttribute[] { new( "id", "second" ), new( "title", "Opening" ) } ), "The dialog did not return the edited, removed and added attributes" );
            dialog.Close();
            return Task.CompletedTask;
        } );

        // #654 and #677. The Code surface works without Formatting. The Full menu stays in GuiSuite.LanguageAndSource.
        await Test( "Code keeps its own actions when the host omits formatting",
            () =>
        {
            var menu = SourceContextMenu.Create( new TextEditor(), SourceGrammar.Xml, _ =>
            {
            }, () =>
            {
            }, _ => null, _ =>
            {
            }, [] );
            var labels = menu.Items.OfType<MenuItem>().Select( item => item.Header as string ).ToList();
            var paste = labels.IndexOf( ControlsText.PasteWithOptions );
            Check( paste >= 0 && labels[ paste + 1 ] == SourceEditingText.SourceCompleteXhtmlMenu );
            Check( labels.Contains( SourceEditingText.GoToMatchingXMLTag ) && !labels.Contains( SourceEditingText.SourceMatchCssBracketMenu ) );
            return Task.CompletedTask;
        } );

        // #654 and #681: a panel refresh preserves an exact row without firing another navigation.
        await Test( "Refreshing source diagnostics keeps the same selection and drops a replaced buffer",
            () =>
        {
            var visits = 0;
            var panel = new SourceDiagnosticsPanel( new NameScope(), _ => visits ++ );
            var buffer = new SourceBuffer( BookSide.Revision, Path, "<p>", false );
            var diagnostic = new SourceDiagnostic( 0, 3, 1, 1, "xml", "Unclosed tag" );
            panel.Refresh( [ buffer ], _ => [ diagnostic ] );
            var list = panel.Content.Children.OfType<ListBox>().Single();
            list.SelectedIndex = 0;
            panel.Refresh( [ buffer ], _ => [ diagnostic ] );
            Check( panel.Content.IsVisible && list.SelectedIndex == 0 && visits == 1 );
            panel.Refresh( [ new SourceBuffer( BookSide.Revision, Path, buffer.Draft, false ) ], _ => [ diagnostic ] );
            Check( list.SelectedItem is null && visits == 1 );
            panel.Refresh( [], _ => [] );
            Check( !panel.Content.IsVisible );
            return Task.CompletedTask;
        } );
    }
}
