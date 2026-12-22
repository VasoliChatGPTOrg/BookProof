using System.Text;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    /// <summary>An OPF file as Calibre keeps it beside a book. It states a publication date, without which a plain PDF has no XMP metadata.</summary>
    private const string LibraryOpf = """
        <?xml version='1.0' encoding='utf-8'?>
        <package xmlns="http://www.idpf.org/2007/opf" unique-identifier="uuid_id" version="2.0">
          <metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf">
            <dc:title>Наслов из библиотеке</dc:title>
            <dc:creator opf:file-as="Anić, Ana" opf:role="aut">Ana Anić</dc:creator>
            <dc:date>2026-05-01T00:00:00+00:00</dc:date>
            <dc:identifier opf:scheme="ISBN">9788652100001</dc:identifier>
            <dc:language>srp</dc:language>
            <meta name="calibre:series" content="Edicija"/>
            <meta name="calibre:series_index" content="2.0"/>
          </metadata>
        </package>
        """;

    // Issue #701 ("a clear user-visible command in the Print workspace"; "cancel or reject unreadable and malformed inputs without
    // partial changes. Keep errors localized"; "effective values in the inspector, preview and PDF agree, while EPUB bytes, canonical
    // metadata and drafts remain unchanged"; "focused GUI evidence for import and cancellation"): the profile command reads an OPF file.
    [ AvaloniaFact( DisplayName = "The profile command reads the metadata of an OPF file into the print as one step, the inspector, the printed metadata page and the PDF state it, and a cancelled picker or a refused file changes nothing" ) ]
    public void PrintMetadataFileImport()
    {
        var ( studio, untouched ) = OpenPrintStyledBook();
        var panel = studio.PrintSettings;
        Execute( studio, "workspace-print" );
        StatePrint( studio, ( "metaPage", PrintSettingValue.Of( true ) ), ( "metaTitle", PrintSettingValue.Of( "Radni naslov" ) ), ( "metaPublisher", PrintSettingValue.Of( "Издавач" ) ) );
        panel.Reveal( PrintSettingCategory.CoverAndMetadata );
        var before = panel.Profile;
        var file = Path.Combine( TempDirectory, "metadata.opf" );

        // The picker asks for OPF files, and leaving it changes nothing.
        string[]? asked = null;
        studio.Files.Pick = ( title, patterns ) =>
        {
            asked = [ title, .. patterns ];
            return Task.FromResult<string?>( null );
        };
        var status = studio.GlobalStatus.Text;
        ImportMetadata();
        Dispatcher.UIThread.RunJobs();
        Assert.True( asked is not null && asked.SequenceEqual( [ PrintSetupText.PrintProfileImportMetadata, "*.opf" ] ), "The picker asked for " + string.Join( ", ", asked ?? [] ) );
        Assert.True( ReferenceEquals( panel.Profile, before ) && studio.GlobalStatus.Text == status, "A cancelled picker changed the profile or reported something: " + studio.GlobalStatus.Text );

        // A file cut short is refused with its reason, and nothing of it is taken.
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( file );
        File.WriteAllText( file, LibraryOpf[ .. ^ 30 ] );
        ImportMetadata();
        Reported( UiText.Format( PrintSetupText.PrintProfileNotImported, "metadata.opf", PrintModelText.PrintMetadataFileNotPackage ) );
        Assert.True( ReferenceEquals( panel.Profile, before ), "A file that is no package document changed the profile" );

        // The fields the file states replace the profile's, the publisher it does not state stays, and the status names what came.
        File.WriteAllText( file, LibraryOpf );
        ImportMetadata();
        string[] stated = [ "metaTitle", "metaAuthor", "metaAuthorSort", "metaLanguage", "metaISBN", "metaSeries", "metaSeriesIndex", "metaPublicationDate" ];
        Reported( UiText.Format( PrintSetupText.PrintProfileMetadataImported, "metadata.opf", string.Join( ", ", stated.Select( key => PrintSettingText.Label( PrintSettingRegistry.Find( key )! ) ) ) ) );
        Assert.True( Shown( "metaTitle" ) == "Наслов из библиотеке" && Shown( "metaAuthor" ) == "Ana Anić" && Shown( "metaLanguage" ) == "sr" && Shown( "metaSeriesIndex" ) == "2" && Shown( "metaPublisher" ) == "Издавач",
            "The inspector does not show the imported fields beside the publisher that was stated before" );
        var print = SettledPrint( studio );
        var pdf = Encoding.UTF8.GetString( print.PagesPdf.AsSpan() );
        Assert.True( new[]
        {
            "Наслов из библиотеке", "Ana Anić", "Издавач", "9788652100001", "Edicija, 2"
        }.All( text => print.PageTexts[ 0 ].Contains( text, StringComparison.Ordinal ) ),
            "The printed metadata page does not hold the imported fields: " + print.PageTexts[ 0 ] );
        Assert.True( new[] { "urn:isbn:9788652100001", "Edicija", "Издавач", "Anić, Ana" }.All( text => pdf.Contains( text, StringComparison.Ordinal ) ), "The PDF does not state the imported fields" );

        Assert.True( panel.UndoChange() && panel.Profile == before, "The import was not a single step to undo" );
        CloseUntouchedPrintBook( studio, untouched, "Importing print metadata changed a book or a draft" );
        return;

        void ImportMetadata() => studio.PrintProfileChoices().Single( choice => choice.Label == PrintSetupText.PrintProfileImportMetadata ).Run();

        void Reported( string expected ) => WaitForUi( () => studio.GlobalStatus.Text == expected, () => studio.GlobalStatus.Text + " instead of " + expected );

        string? Shown( string key ) => ( panel.Editor( key ) as TextBox )?.Text;
    }
}
