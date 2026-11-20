internal sealed partial class GuiSuite
{
    private void AttributeChecks()
    {
        Test( "Attributes renames the selected element's ID with the links to it, adds a permitted class, refuses a duplicate ID and undoes both documents as one step",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            string Chapter() => studio.Session.Project.After!.GetDocumentSource( "second.xhtml" );
            string Navigation() => studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" );
            var chapter = Chapter();
            var navigation = Navigation();
            void SelectHeading()
            {
                editor.TextArea.Focus();
                editor.Select( editor.Text.IndexOf( ">Shared title</h2>", StringComparison.Ordinal ) + 2, 0 );
                Dispatcher.UIThread.RunJobs();
            }

            SelectHeading();
            AttributeDialogRequest? offered = null;
            studio.DialogAnswers.Attributes = request =>
            {
                offered = request;
                return Task.FromResult<ImmutableArray<ElementAttribute>?>( [ new( "id", "start" ) ] );
            };
            Execute( studio, "element-attributes" );
            Check( offered is { Target.Element: "h2" } && offered.Target.Attributes.SequenceEqual( new ElementAttribute[] { new( "id", "target-heading" ) } ) && offered.Permitted.Contains( "class" )
                && studio.GlobalStatus.Text == UiText.Format( UiText.AttributesCouldNotBeChanged, BookProof.Core.Localization.ErrorText.Format( BookProof.Core.Localization.ErrorText.TheIDIsAlreadyUsedInThisDocument, "start" ) )
                && Chapter() == chapter,
                "A duplicate ID was not refused: " + studio.GlobalStatus.Text );

            SelectHeading();
            studio.DialogAnswers.Attributes = _ => Task.FromResult<ImmutableArray<ElementAttribute>?>( [ new( "id", "chapter-two" ), new( "class", "chapter" ) ] );
            Execute( studio, "element-attributes" );
            Check( studio.GlobalStatus.Text == UiText.AttributesChanged && Chapter().Contains( "<h2 id='chapter-two' class=\"chapter\">Shared title</h2>", StringComparison.Ordinal )
                && Navigation().Contains( "second.xhtml#chapter-two", StringComparison.Ordinal ) && editor.Text == Chapter() && studio.Session.Dirty,
                "The ID, its link and the class were not written: " + studio.GlobalStatus.Text );

            Execute( studio, "undo" );
            Check( Chapter() == chapter && Navigation() == navigation, "Undo did not restore both documents" );
            studio.CloseTestSession();
        } );

        Test( "The attributes dialog edits, removes and adds attributes and yields the written attributes when unchanged",
            () =>
        {
            var target = new AttributeTarget( "book.xhtml", 0, "p", [ new( "id", "first" ), new( "class", "body-text" ) ] );
            var dialog = Track( new AttributesDialog( new( target, [ "id", "class", "title", "lang" ] ) ) );
            dialog.Show();
            Check( dialog.Candidate().SequenceEqual( target.Attributes ) && dialog.FindControl<TextBox>( "AttributeValue0" ) is { Text: "first" }
                && dialog.FindControl<ComboBox>( "AttributeNewName" )!.ItemsSource!.Cast<string>().SequenceEqual( new[] { "lang", "title" } ),
                "The dialog did not show the written attributes and the permitted additions" );
            dialog.FindControl<TextBox>( "AttributeValue0" )!.Text = "second";
            dialog.FindControl<CheckBox>( "AttributeRemove1" )!.IsChecked = true;
            dialog.FindControl<ComboBox>( "AttributeNewName" )!.SelectedItem = "title";
            dialog.FindControl<TextBox>( "AttributeNewValue" )!.Text = "Opening";
            Check( dialog.Candidate().SequenceEqual( new ElementAttribute[] { new( "id", "second" ), new( "title", "Opening" ) } ), "The dialog did not return the edited, removed and added attributes" );
            dialog.Close();
        } );
    }
}
