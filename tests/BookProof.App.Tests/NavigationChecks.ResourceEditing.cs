using System.Xml.Linq;

namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    [ AvaloniaFact( DisplayName = "Code edits CSS and package XML with shared history and refreshes Design after Apply" ) ]
    public void CodeEditsCssAndPackageXmlWithSharedHistory()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Pump( studio.Session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) ) );
        Pump( studio.RefreshLiveAsync() );
        var book = studio.Session.Project.After!;
        var path = book.StylesheetPaths.Single();
        var originalCss = book.GetResourceSource( path );
        studio.ActivateBookSource( BookSide.Revision, path );
        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        Assert.False( editor.IsReadOnly );
        var editedCss = originalCss + "\np { font-size: 27px !important; }\n";
        editor.Text = editedCss;
        var buffer = studio.Session.Open( BookSide.Revision, path );
        Assert.True( buffer.Draft == editedCss && buffer.Error is null && book.GetResourceSource( path ) == originalCss );
        Execute( studio, "undo" );
        Assert.True( editor.Text == originalCss && buffer.Draft == originalCss );
        Execute( studio, "redo" );
        Assert.True( editor.Text == editedCss && buffer.Draft == editedCss );

        var malformed = editedCss + "p { content: \"unfinished\n}";
        editor.Text = malformed;
        Pump( studio.WhenIdleAsync() );
        Assert.True( buffer.Draft == malformed && buffer.ValidPreview == editedCss && buffer.Error is not null );
        studio.ActivateBookSource( BookSide.Revision, "book.opf" );
        Execute( studio, "view-code" );
        var packageEditor = studio.Views[ BookSide.Revision ].Editors[ "book.opf" ];
        Assert.True( !packageEditor.IsReadOnly && buffer.Draft == malformed );
        var package = XDocument.Parse( packageEditor.Text );
        package.Descendants().Single( element => element.Name.LocalName == "title" ).Value = "Resource editor title";
        packageEditor.Text = package.ToString( SaveOptions.DisableFormatting );
        studio.Session.UpdateDraft( buffer, editedCss );
        Pump( studio.WhenSettledAsync() );
        Assert.True( studio.CurrentDraftReview is not null );
        Execute( studio, "apply-drafts" );
        Assert.True( !studio.Session.HasDrafts && studio.Session.Project.After!.Title == "Resource editor title" );
        Assert.True( studio.Session.Project.After!.GetResourceSource( path ) == editedCss );

        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design" );
        studio.UpdateLayout();
        Assert.True( studio.Views[ BookSide.Revision ].DesignBlocks.Select( item => item.Value ).OfType<EditableDesignParagraph>()
            .Any( paragraph => paragraph.Display.FontSize == 27 ),
            "Applied CSS did not reach the normal Design view" );
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After!.Title == book.Title && buffer.Draft == originalCss );
        Execute( studio, "redo" );
        Assert.True( studio.Session.Project.After!.Title == "Resource editor title" && buffer.Draft == editedCss );
    }
}
