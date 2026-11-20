using System.Xml.Linq;

internal sealed partial class GuiSuite
{
    private void ResourceEditing()
    {
        Test( "Code edits CSS and package XML with shared history and refreshes Design after Apply",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Pump( studio.Session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) ) );
            Pump( studio.RefreshLiveAsync() );
            var book = studio.Session.Project.After!;
            var path = book.StylesheetPaths.Single();
            var originalCss = book.GetResourceSource( path );
            studio.ActivateBookSource( BookSide.Revision, path );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
            Check( !editor.IsReadOnly );
            var editedCss = originalCss + "\np { font-size: 27px !important; }\n";
            editor.Text = editedCss;
            var buffer = studio.Session.Open( BookSide.Revision, path );
            Check( buffer.Draft == editedCss && buffer.Error is null && book.GetResourceSource( path ) == originalCss );
            Execute( studio, "undo" );
            Check( editor.Text == originalCss && buffer.Draft == originalCss );
            Execute( studio, "redo" );
            Check( editor.Text == editedCss && buffer.Draft == editedCss );

            var malformed = editedCss + "p { content: \"unfinished\n}";
            editor.Text = malformed;
            Pump( studio.PreviewUpdateTask );
            Check( buffer.Draft == malformed && buffer.ValidPreview == editedCss && buffer.Error is not null );
            studio.ActivateBookSource( BookSide.Revision, "book.opf" );
            Execute( studio, "view-code" );
            var packageEditor = studio.Views[ BookSide.Revision ].Editors[ "book.opf" ];
            Check( !packageEditor.IsReadOnly && buffer.Draft == malformed );
            var package = XDocument.Parse( packageEditor.Text );
            package.Descendants().Single( element => element.Name.LocalName == "title" ).Value = "Resource editor title";
            packageEditor.Text = package.ToString( SaveOptions.DisableFormatting );
            studio.Session.UpdateDraft( buffer, editedCss );
            Pump( studio.DraftReviewTask );
            Check( studio.CurrentDraftReview is not null );
            Execute( studio, "apply-drafts" );
            Check( !studio.Session.HasDrafts && studio.Session.Project.After!.Title == "Resource editor title" );
            Check( studio.Session.Project.After!.GetResourceSource( path ) == editedCss );

            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-design" );
            studio.UpdateLayout();
            Check( studio.Views[ BookSide.Revision ].DesignBlocks.Select( item => item.Value ).OfType<EditableDesignParagraph>()
                .Any( paragraph => paragraph.Display.FontSize == 27 ),
                "Applied CSS did not reach the normal Design view" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.Title == book.Title && buffer.Draft == originalCss );
            Execute( studio, "redo" );
            Check( studio.Session.Project.After!.Title == "Resource editor title" && buffer.Draft == editedCss );
            studio.CloseTestSession();
        } );
    }
}
