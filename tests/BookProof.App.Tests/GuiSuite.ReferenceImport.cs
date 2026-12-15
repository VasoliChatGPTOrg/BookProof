using System.Text.Json;
using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void ImportReferencesChecks()
    {
        // #659 and #386 (4323b0db, 97857b05). A read can finish before a preview captures the new revision.
        Test( "Bibliographic import never offers the replacement book for a file chosen in the previous book",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            var session = studio.Session;
            var replacement = Sample( "revision.epub" );
            var path = Path.Combine( TempDirectory, "earlier.bib" );
            File.WriteAllText( path, "@book{first, title={Earlier book}}" );
            var original = session.Project.Citations;
            var offered = false;
            studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( path );
            studio.Files.ReadResource = ( file, _ ) =>
            {
                session.SetBook( BookSide.Revision, replacement );
                return Task.FromResult<ImmutableArray<byte>>( [ .. File.ReadAllBytes( file ) ] );
            };
            studio.DialogAnswers.ReferenceDestination = _ =>
            {
                offered = true;
                return Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Project );
            };

            Execute( studio, "import-references" );
            Check( ReferenceEquals( session.Project.After, replacement ) );
            Check( !offered, "The import offered a destination in the replacement book" );
            Check( ReferenceEquals( original, session.Project.Citations ) && session.HistoryCount == 0 );
            Check( !File.Exists( Path.Combine( TempDirectory, "references.json" ) ) );
        } );

        // #659: a project answer without a project preview must never write the device library.
        Test( "Bibliographic import never substitutes local storage for an unavailable project destination",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var path = Path.Combine( TempDirectory, "library.bib" );
            var local = Path.Combine( TempDirectory, "references.json" );
            File.WriteAllText( path, "@book{one, title={Jedan}}" );
            var version = studio.Session.ChangeVersion;
            studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( path );
            var asked = false;
            studio.DialogAnswers.ReferenceDestination = project =>
            {
                Check( project is null, "An empty window offered a project library" );
                asked = true;
                return Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Project );
            };
            Execute( studio, "import-references" );
            Check( asked && studio.Session.ChangeVersion == version && !File.Exists( local ), "An unavailable project destination wrote a library" );

            studio.DialogAnswers.ReferenceDestination = _ => Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Local );
            Execute( studio, "import-references" );
            Check( File.Exists( local ) && studio.Session.ChangeVersion == version, "Explicit local import did not store the library independently" );
        } );

        // #659: another window can replace the local file while the destination dialog is open.
        Test( "Bibliographic import preserves a newer device library and reports a stale preview",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var selected = Path.Combine( TempDirectory, "incoming.bib" );
            File.WriteAllText( selected, "@book{two, title={Druga knjiga}}" );
            studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( selected );
            var local = Path.Combine( TempDirectory, "references.json" );
            CitationLibrary newer = new()
            {
                Items = [ new( new( "bibtex", "other.bib", "one" ), new()
            {
                Title = "Prva knjiga"
            } ) ]
            };
            var saved = JsonSerializer.SerializeToUtf8Bytes( newer, ReferencePreferenceJson.Default.CitationLibrary );
            studio.DialogAnswers.ReferenceDestination = _ =>
            {
                File.WriteAllBytes( local, saved );
                return Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Local );
            };

            Execute( studio, "import-references" );
            Check( File.ReadAllBytes( local ).AsSpan().SequenceEqual( saved ) );
            Check( studio.GlobalStatus.Text?.Contains( ReferenceUiText.LocalReferenceLibraryChanged, StringComparison.Ordinal ) == true );
        } );

        Test( "Bibliographic import previews project and local changes and preserves a pending XHTML draft",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            const string command = "import-references";
            var path = Path.Combine( TempDirectory, "sources.bib" );
            var local = Path.Combine( TempDirectory, "references.json" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            const string malformed = "<html><p>";
            studio.Session.UpdateDraft( buffer, malformed );
            var history = studio.Session.HistoryCount;
            var version = studio.Session.ChangeVersion;
            studio.Files.Pick = ( title, patterns ) =>
            {
                Check( title == UiText.ImportBibliographicLibrary && patterns.SequenceEqual( [ "*.bib", "*.ris", "*.json" ] ) );
                return Task.FromResult( File.Exists( path ) ? path : null );
            };
            Check( studio.SearchCommandsFor( UiText.ImportBibliographicLibrary ).Any( match => match is { Id: command, DisabledReason: null } ) );
            Execute( studio, command );
            Check( studio.Session.ChangeVersion == version && !File.Exists( local ) );
            File.WriteAllText( path, """
                @book{citanka, title={Čitanka}, author={Žić, Ana}, year=2024}
                @book{citanka, title={Čitanka}, author={Žić, Ana}, year=2024}
                """ );

            var ( first, canceled ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            Check( !ImportButton( first ).IsEnabled );
            SelectScope( first, ReferenceUiText.ReferenceImportProject );
            Check( HasSummary( first, 1, 1 ) && ImportButton( first ).IsEnabled );
            InvokeTextDialogButton( first, ControlsText.Cancel, canceled );
            Check( studio.Session.ChangeVersion == version && studio.Session.HistoryCount == history && !File.Exists( local ) );

            var ( project, importing ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            SelectScope( project, ReferenceUiText.ReferenceImportProject );
            InvokeTextDialogButton( project, UiText.RibbonImport, importing );
            Check( studio.Session.Project.Citations.Items.Single().Metadata.Title == "Čitanka" && studio.Session.HistoryCount == history + 1 );
            Check( buffer is { Draft: malformed, Error: not null } && !File.Exists( local ) );

            var ( saving, storing ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            SelectScope( saving, ReferenceUiText.ReferenceImportProject );
            Check( HasSummary( saving, 0, 2 ) && !ImportButton( saving ).IsEnabled );
            SelectScope( saving, ReferenceUiText.ReferenceImportLocal );
            Check( HasSummary( saving, 1, 1 ) && ImportButton( saving ).IsEnabled );
            InvokeTextDialogButton( saving, UiText.RibbonImport, storing );
            Check( File.Exists( local ) && studio.Session.HistoryCount == history + 1 );

            var ( repeated, unchanged ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            SelectScope( repeated, ReferenceUiText.ReferenceImportLocal );
            Check( HasSummary( repeated, 0, 2 ) && !ImportButton( repeated ).IsEnabled );
            InvokeTextDialogButton( repeated, ControlsText.Cancel, unchanged );
            Check( buffer.Draft == malformed && studio.Session.Project.Citations.Items.Length == 1 );
        } );
    }

    private static Button ImportButton( ReferenceImportDialog dialog ) => dialog.GetVisualDescendants().OfType<Button>()
        .Single( button => Equals( button.Content, UiText.RibbonImport ) );

    private static void SelectScope( ReferenceImportDialog dialog, string label )
    {
        var scope = Find<ComboBox>( dialog, "ReferenceImportDestination" );
        scope.SelectedItem = scope.Items.Cast<object>().Single( item => item.ToString() == label );
    }

    private static bool HasSummary( ReferenceImportDialog dialog, int added, int duplicates ) => dialog.GetVisualDescendants().OfType<TextBlock>()
        .Any( block => block.Text == UiText.Format( ReferenceUiText.ReferenceImportSummary, 2, added, duplicates, 0, 0 ) );
}
