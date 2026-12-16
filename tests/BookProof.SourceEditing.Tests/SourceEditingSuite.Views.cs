using Avalonia.Controls;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.View.TestFixtures;

namespace Vipl.BookProof.SourceEditing.Tests;

internal sealed partial class SourceEditingSuite
{
    private Task ViewChecks()
    {
        // #654 and #667: GuiSuite.AttributeChecks keeps Studio integration. These original dialog assertions run with SourceEditing.
        return Test( "The attributes dialog edits, removes and adds attributes and yields the written attributes when unchanged",
            () =>
        {
            ViewTestHost.Start( new SourceEditingModule().CreateStyles );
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
    }
}
