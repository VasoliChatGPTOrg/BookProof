using System.Text.Json;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    // #659 and #386 (4323b0db, 97857b05). A read can finish before a preview captures the new revision.
    [ AvaloniaFact( DisplayName = "Bibliographic import never offers the replacement book for a file chosen in the previous book" ) ]
    public void BibliographicImportForgetsFileOfPreviousBook()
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
        Assert.True( ReferenceEquals( session.Project.After, replacement ) );
        Assert.False( offered, "The import offered a destination in the replacement book" );
        Assert.True( ReferenceEquals( original, session.Project.Citations ) && session.HistoryCount == 0 );
        Assert.False( File.Exists( Path.Combine( TempDirectory, "references.json" ) ) );
    }

    // #659: a project answer without a project preview must never write the device library.
    [ AvaloniaFact( DisplayName = "Bibliographic import never substitutes local storage for an unavailable project destination" ) ]
    public void BibliographicImportNeverSubstitutesLocalStorage()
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
            Assert.True( project is null, "An empty window offered a project library" );
            asked = true;
            return Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Project );
        };
        Execute( studio, "import-references" );
        Assert.True( asked && studio.Session.ChangeVersion == version && !File.Exists( local ), "An unavailable project destination wrote a library" );

        studio.DialogAnswers.ReferenceDestination = _ => Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Local );
        Execute( studio, "import-references" );
        Assert.True( File.Exists( local ) && studio.Session.ChangeVersion == version, "Explicit local import did not store the library independently" );
    }

    // #659: another window can replace the local file while the destination dialog is open.
    [ AvaloniaFact( DisplayName = "Bibliographic import preserves a newer device library and reports a stale preview" ) ]
    public void BibliographicImportPreservesNewerDeviceLibrary()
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
        Assert.True( File.ReadAllBytes( local ).AsSpan().SequenceEqual( saved ) );
        Assert.Contains( ReferenceUiText.LocalReferenceLibraryChanged, studio.GlobalStatus.Text, StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Bibliographic import previews project and local changes and preserves a pending XHTML draft" ) ]
    public void BibliographicImportPreviewsProject()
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
            Assert.True( title == UiText.ImportBibliographicLibrary && patterns.SequenceEqual( [ "*.bib", "*.ris", "*.json" ] ) );
            return Task.FromResult( File.Exists( path ) ? path : null );
        };
        Assert.Contains( studio.SearchCommandsFor( UiText.ImportBibliographicLibrary ), match => match is { Id: command, DisabledReason: null } );
        Execute( studio, command );
        Assert.True( studio.Session.ChangeVersion == version && !File.Exists( local ) );
        File.WriteAllText( path, """
            @book{citanka, title={Čitanka}, author={Žić, Ana}, year=2024}
            @book{citanka, title={Čitanka}, author={Žić, Ana}, year=2024}
            """ );

        var ( first, canceled ) = OpenViewDialog<ReferenceImportDialog>( studio, command );
        Assert.False( ImportButton( first ).IsEnabled );
        SelectScope( first, ReferenceUiText.ReferenceImportProject );
        Assert.True( HasSummary( first, 1, 1 ) && ImportButton( first ).IsEnabled );
        InvokeTextDialogButton( first, ControlsText.Cancel, canceled );
        Assert.True( studio.Session.ChangeVersion == version && studio.Session.HistoryCount == history && !File.Exists( local ) );

        var ( project, importing ) = OpenViewDialog<ReferenceImportDialog>( studio, command );
        SelectScope( project, ReferenceUiText.ReferenceImportProject );
        InvokeTextDialogButton( project, ControlsText.RibbonImport, importing );
        Assert.True( studio.Session.Project.Citations.Items.Single().Metadata.Title == "Čitanka" && studio.Session.HistoryCount == history + 1 );
        Assert.True( buffer is { Draft: malformed, Error: not null } && !File.Exists( local ) );

        var ( saving, storing ) = OpenViewDialog<ReferenceImportDialog>( studio, command );
        SelectScope( saving, ReferenceUiText.ReferenceImportProject );
        Assert.True( HasSummary( saving, 0, 2 ) && !ImportButton( saving ).IsEnabled );
        SelectScope( saving, ReferenceUiText.ReferenceImportLocal );
        Assert.True( HasSummary( saving, 1, 1 ) && ImportButton( saving ).IsEnabled );
        InvokeTextDialogButton( saving, ControlsText.RibbonImport, storing );
        Assert.True( File.Exists( local ) && studio.Session.HistoryCount == history + 1 );

        var ( repeated, unchanged ) = OpenViewDialog<ReferenceImportDialog>( studio, command );
        SelectScope( repeated, ReferenceUiText.ReferenceImportLocal );
        Assert.True( HasSummary( repeated, 0, 2 ) && !ImportButton( repeated ).IsEnabled );
        InvokeTextDialogButton( repeated, ControlsText.Cancel, unchanged );
        Assert.True( buffer.Draft == malformed && studio.Session.Project.Citations.Items.Length == 1 );
    }

    private static Button ImportButton( Window dialog ) => dialog.GetVisualDescendants().OfType<Button>()
        .Single( button => Equals( button.Content, ControlsText.RibbonImport ) );

    private static void SelectScope( Window dialog, string label )
    {
        var scope = Find<ComboBox>( dialog, "ReferenceImportDestination" );
        scope.SelectedItem = scope.Items.Cast<object>().Single( item => item.ToString() == label );
    }

    private static bool HasSummary( Window dialog, int added, int duplicates ) => dialog.GetVisualDescendants().OfType<TextBlock>()
        .Any( block => block.Text == UiText.Format( ReferenceUiText.ReferenceImportSummary, 2, added, duplicates, 0, 0 ) );
}
