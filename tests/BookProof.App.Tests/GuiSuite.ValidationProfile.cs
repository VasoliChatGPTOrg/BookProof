internal sealed partial class GuiSuite
{
    private void ValidationProfileChecks()
    {
        Test( "Validation profile changes are explicit, validate again under the active profile, decide whether Export is blocked and are saved with the project",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            var source = book.GetDocumentSource( "second.xhtml" ).Replace( "</body>", "<p><mark>Marked</mark></p><p id='target-paragraph'>Duplicate</p></body>", StringComparison.Ordinal );
            Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "validation" );
            var problems = Find<ListBox>( studio, "StudioProblems" );
            string? ExportRefusal() => studio.SearchCommandsFor( "export" ).Single( match => match.Id == "export" ).DisabledReason;
            bool MarkReported() => problems.Items.OfType<InspectionRow>().Any( row => row.Name == "Unapproved element" && row.Value.Contains( "mark", StringComparison.Ordinal ) );
            Check( MarkReported() && ExportRefusal() == UiText.ValidationExportBlocked, "The default profile did not report the element or block Export on the duplicate ID" );

            var original = studio.Session.Project.Profile;
            var version = studio.Session.ChangeVersion;
            studio.DialogAnswers.Profile = _ => Task.FromResult<ValidationProfile?>( null );
            Execute( studio, "validation-profile" );
            Check( ReferenceEquals( studio.Session.Project.Profile, original ) && studio.Session.ChangeVersion == version, "Cancelling the profile dialog changed the profile" );

            studio.DialogAnswers.Profile = current => Task.FromResult<ValidationProfile?>( current with
            {
                AllowedElements = ValidationProfile.Set( current.AllowedElements.Append( "mark" ) )
            } );
            Execute( studio, "validation-profile" );
            Check( studio.Session.Project.Profile.AllowedElements.Contains( "mark" ) && studio.Session.ChangeVersion > version && studio.Session.Dirty
                && studio.GlobalStatus.Text == UiText.ValidationProfileChanged, "Applying a profile was not recorded as an unsaved change" );
            Check( !MarkReported() && ExportRefusal() == UiText.ValidationExportBlocked, "Validation did not run again under the active profile" );

            studio.DialogAnswers.Profile = current => Task.FromResult<ValidationProfile?>( current with
            {
                BlockExportOnErrors = false
            } );
            Execute( studio, "validation-profile" );
            Check( ExportRefusal() is null, "Export stayed blocked after the profile explicitly stopped blocking it" );

            var path = Path.Combine( temp, "profile.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            var saved = Completed( ReviewProject.LoadAsync( path ) ).Profile;
            Check( saved.ToJson() == studio.Session.Project.Profile.ToJson() && !saved.BlockExportOnErrors && saved.AllowedElements.Contains( "mark" ), "The project did not keep the changed profile" );
            studio.CloseTestSession();
        } );

        Test( "The validation profile dialog lists every allowed set, refuses names with whitespace and yields an equal profile when unchanged",
            () =>
        {
            var current = new ValidationProfile();
            var dialog = Track( new ValidationProfileDialog( current ) );
            dialog.Show();
            Check( dialog.Candidate()?.ToJson() == current.ToJson(), "An unchanged dialog changed the profile" );
            var elements = Find<TextBox>( dialog, "ProfileElements" );
            Check( elements.Text!.Split( '\n' ).Length == current.AllowedElements.Count && Find<TabControl>( dialog, "ProfileLists" ).ItemCount == 6 );
            elements.Text += "\nnot allowed";
            Check( dialog.Candidate() is null && Find<TextBlock>( dialog, "ProfileError" ).IsVisible, "A name with whitespace was accepted" );
            elements.Text = elements.Text.Replace( "\nnot allowed", "\nmark", StringComparison.Ordinal );
            Find<CheckBox>( dialog, "ProfileBlockExport" ).IsChecked = false;
            var changed = dialog.Candidate();
            Check( changed is { BlockExportOnErrors: false } && changed.AllowedElements.Contains( "mark" ) && changed.AllowedClasses.SetEquals( current.AllowedClasses ) );
            dialog.Close();
        } );
    }
}
