using Vipl.BookProof.References.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 (owner left the form to the runner; runner decision of 2026-12-18, recorded on the issue): a reference source may name its
/// printed edition by a URN, stored from version 4 of the reference systems entry, and a reference export that writes that edition's page
/// list names it as the EPUB Accessibility 1.1 page break source. This closes the #608 open point "pageBreakSource needs source
/// identifiers" without claiming a source from free text.
/// </summary>
public sealed partial class ReferenceSuite
{
    private const string FirstEditionIsbn = "urn:isbn:9780306406157";

    // Only ISBN (with a valid check digit, stored as ISBN-13), OCLC and UUID URNs are identifiers; free text, a wrong check digit and a
    // malformed number are refused, so no page source is claimed that cannot be checked.
    [ Theory( DisplayName = "A source identifier is an ISBN, OCLC or UUID URN in one stored form, and anything else is refused" ) ]
    [ InlineData( "urn:isbn:978-0-306-40615-7", FirstEditionIsbn ) ]
    [ InlineData( " urn:isbn:0-306-40615-2 ", FirstEditionIsbn ) ]
    [ InlineData( "URN:ISBN:080442957X", "urn:isbn:9780804429573" ) ]
    [ InlineData( "urn:oclc:12345", "urn:oclc:12345" ) ]
    [ InlineData( "urn:uuid:6F9619FF-8B86-D011-B42D-00C04FC964FF", "urn:uuid:6f9619ff-8b86-d011-b42d-00c04fc964ff" ) ]
    [ InlineData( "urn:isbn:978-0-306-40615-8", null ) ]
    [ InlineData( "urn:isbn:0-306-40615-3", null ) ]
    [ InlineData( "ISBN 978-0-306-40615-7", null ) ]
    [ InlineData( "urn:oclc:12a45", null ) ]
    [ InlineData( "urn:uuid:not-a-uuid", null ) ]
    [ InlineData( "", null ) ]
    public void SourceIdentifierForms( string text, string? stored )
    {
        Assert.Equal( stored, ReferenceSourceIdentifier.Normalize( text ) );
        Assert.Equal( stored is not null && stored == text, ReferenceSourceIdentifier.IsStored( text ) );
    }

    // Persistence of the identifier (reference-coordinates.md "Persistence": a format change raises the version and reads the previous
    // ones): version 4 writes and reopens it byte for byte, a version 3 entry without identifiers migrates unchanged, and a version 3 entry
    // that states one, or a version 4 entry with an identifier that is not in its stored form, is refused instead of being adopted.
    [ Fact( DisplayName = "A source identifier survives save and reopen in version 4, version 3 migrates, and an earlier or malformed identifier is refused" ) ]
    public async Task SourceIdentifierPersistence()
    {
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        var library = WithFirstEditionIdentifier( LocatorSystems() );
        var directory = Directory.CreateTempSubdirectory( "bookproof-source-identifier-" ).FullName;
        try
        {
            session.ChangeReferences( session.Project.References, library );
            var ( path, _ ) = await SavedAndReopened( session.Project, directory, "identified", library );
            var json = await ReadReferenceEntry( path );
            Assert.Contains( $"\"identifier\": \"{FirstEditionIsbn}\"", json, StringComparison.Ordinal );
            Assert.Contains( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", json, StringComparison.Ordinal );

            var plain = LocatorSystems();
            session.ChangeReferences( session.Project.References, plain );
            var ( legacy, _ ) = await SavedAndReopened( session.Project, directory, "legacy", plain );
            var current = await ReadReferenceEntry( legacy );
            await WriteReferenceEntry( legacy, AsVersion( current, ReferenceSystemLibrary.CorrespondenceVersion ) );
            var migrated = await ReferenceProject.LoadAsync( legacy, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( migrated.References == plain && migrated.References.SchemaVersion == ReferenceSystemLibrary.CurrentVersion, "A version 3 entry did not migrate unchanged" );

            await RefusedReferenceEntries( path,
                json,
                [ ( AsVersion( json, ReferenceSystemLibrary.CorrespondenceVersion ), ReferencesErrors.InvalidReferenceSystems ),
                    ( json.Replace( FirstEditionIsbn, "ISBN 978-0-306-40615-7", StringComparison.Ordinal ), ReferencesErrors.InvalidReferenceSystems ) ] );
        }
        finally
        {
            Directory.Delete( directory, true );
        }

        static string AsVersion( string json, int version ) =>
            json.Replace( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", $"\"schemaVersion\": {version}", StringComparison.Ordinal );
    }

    // The export side of the decision (EPUB Accessibility 1.1 pageBreakSource and the pageNavigation and pageBreakMarkers features): a page
    // list of a source edition that states an identifier names it in the copy's package once, a source without one, a canonical scheme and
    // readable markers without a page list write none of it, and the revision's package is untouched.
    [ Fact( DisplayName = "A page-list export names its identified source edition as the page break source, and an unidentified or canonical one claims none" ) ]
    public async Task PageBreakSourceExport()
    {
        var revision = await LocatorBook();
        var package = Package( revision );
        var identified = WithFirstEditionIdentifier( LocatorSystems() );

        var pages = await ReferenceExport.ExportAsync( revision, identified, KantA.Id, pageList: true, TestContext.Current.CancellationToken );
        var exported = await Book.LoadBytesAsync( "identified.epub", pages.Bytes, ct: TestContext.Current.CancellationToken );
        var opf = Package( exported );
        Assert.Equal( FirstEditionIsbn, pages.Report.PageBreakSource );
        Assert.Single( Occurrences( opf, $"<meta property=\"a11y:pageBreakSource\">{FirstEditionIsbn}</meta>" ) );
        Assert.Single( Occurrences( opf, "<meta property=\"schema:accessibilityFeature\">pageNavigation</meta>" ) );
        Assert.Single( Occurrences( opf, "<meta property=\"schema:accessibilityFeature\">pageBreakMarkers</meta>" ) );

        var unidentified = await ReferenceExport.ExportAsync( revision, LocatorSystems(), KantA.Id, pageList: true, TestContext.Current.CancellationToken );
        var markersOnly = await ReferenceExport.ExportAsync( revision, identified, KantA.Id, pageList: false, TestContext.Current.CancellationToken );
        var canonical = await ReferenceExport.ExportAsync( revision, identified, Stephanus.Id, pageList: true, TestContext.Current.CancellationToken );
        foreach ( var result in new[] { unidentified, markersOnly, canonical } )
        {
            var copy = await Book.LoadBytesAsync( "copy.epub", result.Bytes, ct: TestContext.Current.CancellationToken );
            Assert.Null( result.Report.PageBreakSource );
            Assert.DoesNotContain( "pageBreakSource", Package( copy ), StringComparison.Ordinal );
        }

        Assert.Equal( package, Package( revision ) );
        return;

        static string Package( Book book ) => Book.Decode( book.Resources[ book.PackagePath! ] );

        static IEnumerable<int> Occurrences( string text, string value )
        {
            for ( var index = text.IndexOf( value, StringComparison.Ordinal ); index >= 0; index = text.IndexOf( value, index + 1, StringComparison.Ordinal ) )
            {
                yield return index;
            }
        }
    }

    /// <summary>The library with the first edition of the Critique, the source of the A pagination, identified by its ISBN.</summary>
    private static ReferenceSystemLibrary WithFirstEditionIdentifier( ReferenceSystemLibrary library ) => library with
    {
        Sources = [ .. library.Sources.Select( source => source.Id == KantA.Source ? source with
        {
            Identifier = FirstEditionIsbn
        } : source ) ]
    };
}
