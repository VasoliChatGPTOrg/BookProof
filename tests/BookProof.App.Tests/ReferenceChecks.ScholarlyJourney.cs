using PeachDrawing.PDF;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    // Issue #428, representative scenario 4: "Write a scholarly chapter using an actual Zotero library, generate a bibliography, and produce a
    // portable EPUB and print PDF without requiring the recipient to install BookProof or Zotero." Other checks protect the library, the citation,
    // the bibliography and both files alone. Here one chapter goes through all of them, and Zotero is closed as soon as its records are chosen.
    // The scripted library stands in for a real account, which no runner has.
    [ AvaloniaFact( DisplayName = "A chapter that cites a book of the Zotero library reaches its reader as an EPUB and a PDF with the citation and the bibliography, without Zotero" ) ]
    public void ZoteroChapterReachesReader()
    {
        const string cited = "(Kant, 1787, p. 75)", title = "Kritik der reinen Vernunft", heading = "Literatura";
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        var ( studio, _, _ ) = OpenCitationInsertion( withRecords: false );
        try
        {
            SetZoteroConnected( studio, true );
            var ( choosing, library, editions ) = OpenKantEditions( studio );
            editions.SelectAll();
            ClickNamed( library, "ZoteroLibraryAdd" );
            Pump( choosing );
            SetZoteroConnected( studio, false );
            ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
            var asked = ScriptedZotero.Requests.Count;

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", CitationInsertCaret, 0 );
            var ( citation, inserting ) = OpenViewDialog<CitationInsertDialog>( studio, "add-citation" );
            Find<ComboBox>( citation, "CitationInsertRecords" ).SelectedIndex = 1;
            ClickNamed( citation, "CitationInsertAdd" );
            Find<ComboBox>( citation, "CitationInsertLocatorType" ).SelectedIndex = 1;
            Find<TextBox>( citation, "CitationInsertLocatorValue" ).Text = "75";
            Dispatcher.UIThread.RunJobs();
            InvokeTextDialogButton( citation, ReferenceUiText.InsertCitation, inserting );
            UseBibliographySettings( studio, heading, 2, BibliographyPlacement.OwnDocument );
            var ( bibliography, placing ) = OpenViewDialog<BibliographyDialog>( studio, "insert-bibliography" );
            InvokeTextDialogButton( bibliography, ReferenceUiText.BibliographyInsert, placing );

            var ( epub, pdf ) = ( Path.Combine( TempDirectory, "chapter.epub" ), Path.Combine( TempDirectory, "chapter.pdf" ) );
            Pump( studio.ExportRevisionToAsync( epub ) );
            studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( pdf );
            Execute( studio, "print-export-pdf" );
            Pump( studio.WhenIdleAsync() );

            var received = Completed( Book.LoadAsync( epub ) );
            var printed = PdfPageSource.Open( File.ReadAllBytes( pdf ) );
            ExpectReadable( "EPUB", string.Join( ' ', received.Documents.Select( document => document.Dom.Body!.TextContent ) ) );
            ExpectReadable( "PDF", string.Join( ' ', Enumerable.Range( 0, printed.PageCount ).Select( page => printed.GetText( page ).Text ) ) );
            Assert.DoesNotContain( received.Resources.Values.Select( Book.Decode ), content => content.Contains( "KANT17", StringComparison.Ordinal ) || content.Contains( "user:7001", StringComparison.Ordinal ) );
            Assert.Equal( asked, ScriptedZotero.Requests.Count );
        }
        finally
        {
            CloseZoteroLibraryWorkspace( studio );
        }

        return;

        // The first edition is in the project but not cited, so the reader must not find it in the bibliography.
        static void ExpectReadable( string file, string text )
        {
            Assert.Contains( cited, text, StringComparison.Ordinal );
            var list = text[ text.LastIndexOf( heading, StringComparison.Ordinal ) .. ];
            Assert.True( list.StartsWith( heading, StringComparison.Ordinal ) && list.Contains( title, StringComparison.Ordinal ) && list.Contains( "1787", StringComparison.Ordinal ) && !list.Contains( "1781", StringComparison.Ordinal ),
                $"The bibliography of the {file} is not the cited edition alone: {list}" );
        }
    }
}
