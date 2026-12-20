namespace Vipl.BookProof.App.Tests;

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
            Check( MarkReported() && ExportRefusal() == ShellText.ValidationExportBlocked, "The default profile did not report the element or block Export on the duplicate ID" );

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
            Check( !MarkReported() && ExportRefusal() == ShellText.ValidationExportBlocked, "Validation did not run again under the active profile" );

            studio.DialogAnswers.Profile = current => Task.FromResult<ValidationProfile?>( current with
            {
                BlockExportOnErrors = false
            } );
            Execute( studio, "validation-profile" );
            Check( ExportRefusal() is null, "Export stayed blocked after the profile explicitly stopped blocking it" );

            var path = Path.Combine( TempDirectory, "profile.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            var saved = Completed( ReviewProject.LoadAsync( path ) ).Profile;
            Check( saved.ToJson() == studio.Session.Project.Profile.ToJson() && !saved.BlockExportOnErrors && saved.AllowedElements.Contains( "mark" ), "The project did not keep the changed profile" );
            return;
            string? ExportRefusal() => studio.SearchCommandsFor( "export" ).Single( match => match.Id == "export" ).DisabledReason;
            bool MarkReported() => problems.Items.OfType<InspectionRow>().Any( row => row.Name == "Unapproved element" && row.Value.Contains( "mark", StringComparison.Ordinal ) );
        } );

        Test( "Wrap and list commands refuse elements the active profile does not permit before the draft changes, and Apply refuses typed ones by name",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            ChangeProfile( studio, profile => profile with
            {
                AllowedElements = ValidationProfile.Set( profile.AllowedElements.Where( tag => tag is not ( HtmlTags.UnorderedList or HtmlTags.Superscript ) ) )
            } );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
            var draft = buffer.Draft;
            editor.TextArea.Focus();
            editor.Select( editor.Text.IndexOf( "OCR error", StringComparison.Ordinal ), "OCR".Length );
            studio.DialogAnswers.SourceTag = _ => Task.FromResult<string?>( HtmlTags.Superscript );
            Execute( studio, "source-wrap" );
            // #654. Both source edits and list commands use the profile refusal from SourceEditing.
            CheckRefusal( "<sup>" );
            editor.CaretOffset = editor.Text.IndexOf( "OCR error", StringComparison.Ordinal );
            Execute( studio, "list" );
            CheckRefusal( "<ul>" );

            var typed = draft.Replace( "</body>", "<ul><li>Typed list</li></ul></body>", StringComparison.Ordinal );
            studio.Session.UpdateDraft( buffer, typed );
            var committed = Snapshot( studio.Session.Project.After! );
            Execute( studio, "apply-drafts" );
            Check( buffer.Draft == typed && Preserved( studio.Session.Project.After!, committed ) && studio.GlobalStatus.Text?.Contains( "<ul>", StringComparison.Ordinal ) == true,
                "Apply did not refuse a typed element by name: " + studio.GlobalStatus.Text );
            return;

            void CheckRefusal( string element )
            {
                Check( buffer.Draft == draft, $"Refusing {element} changed the draft" );
                Check( studio.GlobalStatus.Text == UiText.Format( SourceEditingText.TheActiveProfileDoesNotPermitElements, element ), $"Unexpected refusal for {element} in {studio.GlobalStatus.Text}" );
            }
        } );

        Test( "The validation profile dialog lists every allowed set, refuses names with whitespace and yields an equal profile when unchanged",
            () =>
        {
            var current = new ValidationProfile();
            ValidationProfileDialog view = new( current );
            var dialog = TrackView( view );
            dialog.Show();
            Check( view.Candidate()?.ToJson() == current.ToJson(), "An unchanged dialog changed the profile" );
            var elements = Find<TextBox>( dialog, "ProfileElements" );
            Check( elements.Text!.Split( '\n' ).Length == current.AllowedElements.Count && Find<TabControl>( dialog, "ProfileLists" ).ItemCount == 6 );
            elements.Text += "\nnot allowed";
            Check( view.Candidate() is null && Find<TextBlock>( dialog, "ProfileError" ).IsVisible, "A name with whitespace was accepted" );
            elements.Text = elements.Text.Replace( "\nnot allowed", "\nmark", StringComparison.Ordinal );
            Find<CheckBox>( dialog, "ProfileBlockExport" ).IsChecked = false;
            Find<CheckBox>( dialog, "ProfileGeneratedStyles" ).IsChecked = false;
            var changed = view.Candidate();
            Check( changed is { BlockExportOnErrors: false, AllowGeneratedStyleClasses: false } && changed.AllowedElements.Contains( "mark" ) && changed.AllowedClasses.SetEquals( current.AllowedClasses ) );
            dialog.Close();
        } );
    }
}
