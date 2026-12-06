using System.Globalization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>Regional formats that differ from the invariant culture in digits, separators, casing and comparison.</summary>
    private static readonly string[] RegionalFormats = [ "de-DE", "tr-TR", "sr-Latn-RS", "ar-SA" ];

    private async Task CultureIndependenceChecks()
    {
        await Test( "A validation report and a project archive read the same under every regional format as under the invariant culture",
            async () =>
            {
                var directory = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString( "N" ) );
                Directory.CreateDirectory( Path.Combine( directory, "Images" ) );
                try
                {
                    await File.WriteAllTextAsync( Path.Combine( directory, "Index.html" ), "<html><head><title>Ispis</title><link rel='stylesheet' href='Images/Style.css'/></head><body><p id='p'>Iİıi 1234,5</p><img src='Images/Pixel.png' alt='Pixel'/></body></html>" ).ConfigureAwait( false );
                    await File.WriteAllTextAsync( Path.Combine( directory, "Images/Style.css" ), "p { color: #333; }" ).ConfigureAwait( false );
                    await File.WriteAllBytesAsync( Path.Combine( directory, "Images/Pixel.png" ), Convert.FromBase64String( "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=" ) ).ConfigureAwait( false );
                    var book = await Book.LoadAsync( Path.Combine( directory, "Index.html" ) ).ConfigureAwait( false );
                    var archive = Path.Combine( directory, "culture.bookproof" );
                    await new ReviewProject
                    {
                        Before = book
                    }.SaveAsync( archive ).ConfigureAwait( false );

                    var expected = await UnderCulture( CultureInfo.InvariantCulture, () => ReportAndArchive( book, archive ) ).ConfigureAwait( false );
                    foreach ( var name in RegionalFormats )
                    {
                        var actual = await UnderCulture( CultureInfo.GetCultureInfo( name ), () => ReportAndArchive( book, archive ) ).ConfigureAwait( false );
                        Check( actual.SequenceEqual( expected ), $"{name} changed the report or the archive it read." );
                    }
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } ).ConfigureAwait( false );
    }

    /// <summary>The text, HTML and JSON of one validation report and the resources of one archive, as one comparable sequence.</summary>
    private static async Task<string[]> ReportAndArchive( Book book, string archive )
    {
        var rows = new List<InspectionRow>
        {
            new( "Issues", "Broken internal link", "missing", "Index.html#ref", "Error", "Detail 1234.5" ),
            new( "Issues", "Unapproved class", "İnfo", "Index.html · p", "Warning" )
        };
        var report = ValidationReportSnapshot.Capture( book, book, new ValidationProfile(), 1234, rows, validatedAt: new DateTimeOffset( 2026, 12, 3, 10, 30, 0, TimeSpan.Zero ) )
            .Export( "0.3.0.1234", 1235, true, false, [], new DateTimeOffset( 2026, 12, 3, 11, 0, 0, TimeSpan.Zero ) );
        var loaded = await ReviewProject.LoadAsync( archive ).ConfigureAwait( false );
        var resources = loaded.Before!.Resources
            .OrderBy( entry => entry.Key, StringComparer.Ordinal )
            .Select( entry => entry.Key + "=" + Convert.ToBase64String( entry.Value.AsSpan() ) );
        return [ ValidationReportExport.ToText( report ), ValidationReportExport.ToHtml( report ), ValidationReportExport.ToJson( report ), .. resources ];
    }

    /// <summary>Runs work with a regional format while the interface language stays fixed, then restores both.</summary>
    private static async Task<T> UnderCulture<T>( CultureInfo culture, Func<Task<T>> work )
    {
        var ( format, language ) = ( CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture );
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            return await work().ConfigureAwait( false );
        }
        finally
        {
            ( CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture ) = ( format, language );
        }
    }
}
