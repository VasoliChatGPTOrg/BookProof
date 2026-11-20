internal sealed partial class GuiSuite
{
    private void FileStructureChecks()
    {
        Test( "Book renames, reorders and adds revision documents with their links, refuses removing a linked file, follows the active document and undoes each step",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            var original = Snapshot( studio.Session.Project.After! );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            string[] Spine() => [ .. studio.Session.Project.After!.Documents.Select( document => document.Path ) ];
            void Select( string path )
            {
                tree.SelectedItem = TreeNodes( tree ).Single( node => node.Tag is DocumentLocation { Side: BookSide.Revision, SourceOffset: null, ElementId: null } location && location.Path == path );
                Dispatcher.UIThread.RunJobs();
            }

            Select( "second.xhtml" );
            FileNameRequest? asked = null;
            studio.DialogAnswers.FileName = request =>
            {
                asked = request;
                return Task.FromResult<FileNameChoice?>( new( "chapter-two.xhtml", null ) );
            };
            Execute( studio, "file-rename" );
            Check( asked is { Name: "second.xhtml", DocumentTitle: null } && !studio.Session.Project.After!.Resources.ContainsKey( "second.xhtml" ) && Spine().SequenceEqual( new[] { "book.xhtml", "chapter-two.xhtml" } )
                && studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" ).Contains( "href='chapter-two.xhtml#target-heading'", StringComparison.Ordinal ) && studio.State.ActivePath == "chapter-two.xhtml"
                && studio.GlobalStatus.Text == UiText.Format( UiText.FileRenamed, "second.xhtml", "chapter-two.xhtml" ),
                "Renaming did not move the document, its link and the active document: " + studio.GlobalStatus.Text );

            Select( "chapter-two.xhtml" );
            var version = studio.Session.ChangeVersion;
            Execute( studio, "file-remove" );
            Check( studio.Session.ChangeVersion == version && studio.Session.Project.After!.Resources.ContainsKey( "chapter-two.xhtml" )
                && studio.GlobalStatus.Text == UiText.Format( UiText.FileOperationFailed, BookProof.Core.Localization.ErrorText.Format( BookProof.Core.Localization.ErrorText.TheFileIsStillReferenced, "chapter-two.xhtml", 1, "nav.xhtml" ) ),
                "A linked file was removed: " + studio.GlobalStatus.Text );

            Select( "chapter-two.xhtml" );
            Execute( studio, "file-move-up" );
            Check( Spine().SequenceEqual( new[] { "chapter-two.xhtml", "book.xhtml" } ), "The document did not move earlier in the spine" );

            Select( "chapter-two.xhtml" );
            studio.DialogAnswers.FileName = request => Task.FromResult<FileNameChoice?>( new( "appendix.xhtml", "Appendix" ) );
            Execute( studio, "file-add-document" );
            Check( Spine().SequenceEqual( new[] { "chapter-two.xhtml", "appendix.xhtml", "book.xhtml" } ) && studio.State.ActivePath == "appendix.xhtml"
                && studio.Session.Project.After!.GetDocumentSource( "appendix.xhtml" ).Contains( "<h1>Appendix</h1>", StringComparison.Ordinal ),
                "The new document was not added after the selection and opened" );

            Execute( studio, "undo", "undo", "undo" );
            Check( studio.Session.Project.After!.Resources.Count == original.Count && Preserved( studio.Session.Project.After!, original ), "Undo did not restore the files" );
            studio.CloseTestSession();
        } );

        Test( "The file name dialog asks for a name, and for a new document also its title",
            () =>
        {
            var rename = Track( new FileNameDialog( new( UiText.RenameFile, "second.xhtml" ) ) );
            rename.Show();
            Check( rename.FindControl<TextBox>( "FileName" ) is { Text: "second.xhtml" } && rename.FindControl<TextBox>( "FileDocumentTitle" ) is null && rename.Candidate() == new FileNameChoice( "second.xhtml", null ),
                "The rename dialog did not offer only the file name" );
            rename.Close();
            var add = Track( new FileNameDialog( new( UiText.AddDocument, "new-document.xhtml", UiText.NewDocumentTitle ) ) );
            add.Show();
            add.FindControl<TextBox>( "FileDocumentTitle" )!.Text = "Appendix";
            Check( add.Candidate() == new FileNameChoice( "new-document.xhtml", "Appendix" ), "The add dialog did not return the name and title" );
            add.Close();
        } );
    }
}
