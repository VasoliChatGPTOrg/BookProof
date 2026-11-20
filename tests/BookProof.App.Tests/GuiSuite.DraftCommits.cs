internal sealed partial class GuiSuite
{
    private const string DraftStylesheet = "style.css";

    private void DraftCommitChecks()
    {
        Test( "Apply, Save and Export commit the same drafts in active, inactive and stylesheet resources, and all three refuse an invalid draft by name",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, StylesheetNavigationBook() ) );
            Execute( studio, "view-code" );
            var round = 0;
            void DraftEverywhere()
            {
                round ++;
                foreach ( var ( path, from, to ) in new[]
                {
                    ( "book.xhtml", "</body>", $"<p>Active draft {round}</p></body>" ),
                    ( "second.xhtml", "</body>", $"<p>Inactive draft {round}</p></body>" ),
                    ( DraftStylesheet, "}", $"}} /* round {round} */" )
                } )
                {
                    var buffer = studio.Session.Open( BookSide.Revision, path );
                    studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( from, to, StringComparison.Ordinal ) );
                }
            }

            bool Committed( Book book ) => book.GetResourceSource( "book.xhtml" ).Contains( $"Active draft {round}", StringComparison.Ordinal )
                && book.GetResourceSource( "second.xhtml" ).Contains( $"Inactive draft {round}", StringComparison.Ordinal )
                && book.GetResourceSource( DraftStylesheet ).Contains( $"/* round {round} */", StringComparison.Ordinal );

            DraftEverywhere();
            Check( studio.State.ActivePath == "book.xhtml" && studio.Session.Buffers.Count( buffer => buffer.Modified ) == 3 );
            var second = studio.Session.FindBuffer( BookSide.Revision, "second.xhtml" )!;
            var valid = second.Draft;
            studio.Session.UpdateDraft( second, "<invalid" );
            var drafts = studio.Session.Buffers.ToDictionary( buffer => buffer.Path, buffer => buffer.Draft );
            var committed = Snapshot( studio.Session.Project.After! );
            foreach ( var ( command, fragment ) in new[]
            {
                ( "apply-drafts", UiText.BeforeApplyingFragment ),
                ( "save", UiText.BeforeSavingFragment ),
                ( "export", UiText.BeforeExportingFragment )
            } )
            {
                var refusal = studio.SearchCommandsFor( command ).Single( match => match.Id == command ).DisabledReason;
                Check( refusal == UiText.Format( UiText.FixOrDiscardTheInvalidDraftInBefore, "second.xhtml", fragment ), $"{command} did not refuse the invalid inactive draft by name: {refusal}" );
                Execute( studio, command );
            }

            Check( Preserved( studio.Session.Project.After!, committed ) && studio.Session.Buffers.All( buffer => buffer.Draft == drafts[ buffer.Path ] ),
                "A refused command changed the book or a draft" );

            studio.Session.UpdateDraft( second, valid );
            Execute( studio, "apply-drafts" );
            Check( Committed( studio.Session.Project.After! ) && !studio.Session.HasDrafts, "Apply did not commit every draft" );

            DraftEverywhere();
            var projectPath = Path.Combine( temp, "drafts.bookproof" );
            Pump( studio.SaveProjectToAsync( projectPath ) );
            Check( !studio.Session.HasDrafts && Committed( Completed( ReviewProject.LoadAsync( projectPath ) ).After! ), "Save did not commit every draft" );

            DraftEverywhere();
            var exportPath = Path.Combine( temp, "drafts.epub" );
            Pump( studio.ExportRevisionToAsync( exportPath ) );
            Check( !studio.Session.HasDrafts && Committed( Completed( Book.LoadAsync( exportPath ) ) ), "Export did not commit every draft" );
            studio.CloseTestSession();
        } );
    }

    private static T Completed<T>( Task<T> task )
    {
        Pump( task );
        return task.Result;
    }

    /// <summary>The navigation book with an editable stylesheet in its manifest.</summary>
    private Book StylesheetNavigationBook()
    {
        var book = NavigationBook();
        book.Resources[ DraftStylesheet ] = [ .. System.Text.Encoding.UTF8.GetBytes( "p { margin: 0 }" ) ];
        var package = Book.ReadXml( book.Resources[ book.PackagePath! ] );
        var ns = package.Root!.Name.Namespace;
        package.Descendants( ns + "manifest" ).Single().Add( new System.Xml.Linq.XElement( ns + "item",
            new System.Xml.Linq.XAttribute( "id", "style" ),
            new System.Xml.Linq.XAttribute( "href", DraftStylesheet ),
            new System.Xml.Linq.XAttribute( "media-type", "text/css" ) ) );
        book.Resources[ book.PackagePath! ] = [ .. System.Text.Encoding.UTF8.GetBytes( package.ToString() ) ];
        return Completed( Book.LoadBytesAsync( book.Name, Completed( book.ExportBytesAsync() ) ) );
    }
}
