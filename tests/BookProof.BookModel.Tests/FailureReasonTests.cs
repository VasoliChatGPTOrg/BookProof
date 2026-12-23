using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using Vipl.BookProof.BookModel.Localization;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

/// <summary>
/// #521 asks for "status/progress/error messages" in the interface language with "no ... silent English fallback", and AGENTS.md
/// for user-facing errors in the owning catalog. Every reason here comes from a failure that .NET really raises, so a new
/// wording of .NET fails a check instead of returning to English.
/// </summary>
public sealed class FailureReasonTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory( "bookproof-reasons-" );

    private string FilePath => Path.Combine( _folder.FullName, "knjiga.epub" );

    public FailureReasonTests() => File.WriteAllText( FilePath, "x" );

    public void Dispose() => _folder.Delete( true );

    private static async Task<string> ReasonAsync( Exception error, string language ) => await Task.Run( () =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
        return FailureReason.Of( error );
    } );

    /// <summary>English keeps the words of .NET, and Serbian says them in both scripts with the facts that the reader needs.</summary>
    private static async Task RecognizedAsync( Exception error, params string[] facts )
    {
        Assert.Equal( error.Message, await ReasonAsync( error, "en" ) );
        var ( latin, cyrillic ) = ( await ReasonAsync( error, "sr-Latn" ), await ReasonAsync( error, "sr-Cyrl" ) );
        Assert.DoesNotContain( "Sistem javlja", latin );
        Assert.NotEqual( error.Message, latin );
        Assert.Contains( cyrillic, letter => letter is >= '\u0400' and <= '\u04FF' );
        Assert.All( facts, fact => Assert.Contains( fact, latin ) );
        Assert.All( facts, fact => Assert.Contains( fact, cyrillic ) );
    }

    [ Fact ]
    public async Task FileFailuresNameTheirPath()
    {
        await using ( new FileStream( FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None ) )
        {
            await RecognizedAsync( Assert.Throws<IOException>( () => File.ReadAllText( FilePath ) ), FilePath );
        }
        var missing = Path.Combine( _folder.FullName, "nema.epub" );
        await RecognizedAsync( Assert.Throws<FileNotFoundException>( () => File.ReadAllText( missing ) ), missing );
        var elsewhere = Path.Combine( _folder.FullName, "nema", "a.epub" );
        await RecognizedAsync( Assert.Throws<DirectoryNotFoundException>( () => File.ReadAllText( elsewhere ) ), elsewhere );
        await RecognizedAsync( Assert.Throws<UnauthorizedAccessException>( () => File.ReadAllText( _folder.FullName ) ), _folder.FullName );
        await RecognizedAsync( Assert.Throws<IOException>( () => new FileStream( FilePath, FileMode.CreateNew ) ), FilePath );
        Assert.Equal( $"Datoteka „{missing}” ne postoji.", await ReasonAsync( Assert.Throws<FileNotFoundException>( () => File.ReadAllText( missing ) ), "sr-Latn" ) );
    }

    [ Fact ]
    public async Task FolderWithoutRightsNamesItsPath()
    {
        Assert.SkipWhen( Environment.IsPrivilegedProcess, "An administrator may write everywhere." );
        if ( OperatingSystem.IsWindows() )
        {
            Assert.Skip( "Uses the modes of a Unix folder." );
            return;
        }
        var closed = _folder.CreateSubdirectory( "zatvoreno" );
        File.SetUnixFileMode( closed.FullName, UnixFileMode.UserRead );
        try
        {
            var path = Path.Combine( closed.FullName, "a.epub" );
            await RecognizedAsync( Assert.Throws<UnauthorizedAccessException>( () => File.WriteAllText( path, "x" ) ), path );
        }
        finally
        {
            File.SetUnixFileMode( closed.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute );
        }
    }

    // Linux has a device that is always full. Windows words this failure in its own language, so its number decides.
    [ Fact ]
    public async Task FullDiskNamesItsPath()
    {
        Assert.SkipUnless( OperatingSystem.IsLinux(), "Uses /dev/full." );
        var full = Assert.ThrowsAny<IOException>( () => File.WriteAllText( "/dev/full", new( 'x', 100_000 ) ) );
        Assert.Equal( "Na disku nema dovoljno mesta za „/dev/full”.", await ReasonAsync( full, "sr-Latn" ) );
    }

    [ Fact ]
    public async Task DamagedArchivesAreExplained()
    {
        var archive = Archive();
        await RecognizedAsync( Assert.ThrowsAny<InvalidDataException>( () => ReadArchive( archive[ .. 200 ] ) ), "ZIP" );
        var recognized = 0;
        for ( var position = 0; position < archive.Length; position ++ )
        {
            var damaged = archive.ToArray();
            damaged[ position ] ^= 0x5A;
            if ( Record.Exception( () => ReadArchive( damaged ) ) is not InvalidDataException error )
                continue;
            Assert.DoesNotContain( "Sistem javlja", await ReasonAsync( error, "sr-Latn" ) );
            recognized ++;
        }
        Assert.True( recognized > 100 );
    }

    private static byte[] Archive()
    {
        using MemoryStream stream = new();
        using ( ZipArchive archive = new( stream, ZipArchiveMode.Create, true ) )
        {
            using StreamWriter writer = new( archive.CreateEntry( "a.txt" ).Open() );
            writer.Write( string.Join( ' ', Enumerable.Range( 0, 900 ) ) );
        }
        return stream.ToArray();
    }

    private static void ReadArchive( byte[] content )
    {
        using ZipArchive archive = new( new MemoryStream( content ) );
        foreach ( var entry in archive.Entries )
        {
            using StreamReader reader = new( entry.Open() );
            reader.ReadToEnd();
        }
    }

    [ Theory ]
    [ InlineData( "<a>\n<b></a>", "„b”", "„a”", "Red 2, položaj 6." ) ]
    [ InlineData( "<a><b>", "b, a" ) ]
    [ InlineData( "<a b=1/>", "„1”" ) ]
    [ InlineData( "<a b></a>", "„=”" ) ]
    [ InlineData( "<a b='1'c='2'/>", "„c”" ) ]
    [ InlineData( "<a b='1' b='2'/>", "„b”" ) ]
    [ InlineData( "<a b='<'/>", "0x3C" ) ]
    [ InlineData( "<a>\u0001</a>", "0x01" ) ]
    [ InlineData( "<1a/>", "„1”" ) ]
    [ InlineData( "<a$/>", "„$”" ) ]
    [ InlineData( "<a>&nbsp;</a>", "„nbsp”" ) ]
    [ InlineData( "<a>& b</a>", "Red 1, položaj 5." ) ]
    [ InlineData( "<a>&#x;</a>" ) ]
    [ InlineData( "<a>&#;</a>" ) ]
    [ InlineData( "<x:a/>", "„x”" ) ]
    [ InlineData( "<a/><b/>" ) ]
    [ InlineData( "" ) ]
    [ InlineData( "tekst" ) ]
    [ InlineData( "</a>" ) ]
    [ InlineData( "<a b='1/>" ) ]
    [ InlineData( "<a>]]></a>" ) ]
    [ InlineData( "<a><!-- -- --></a>" ) ]
    [ InlineData( "<a><![CDATA[x</a>", "CDATA" ) ]
    [ InlineData( " <?xml version='1.0'?><a/>" ) ]
    [ InlineData( "<?xml version='2.0'?><a/>", "„2.0”" ) ]
    [ InlineData( "<!DOCTYPE a><a/>", "DTD" ) ]
    [ InlineData( "<a xmlns:p=''/>" ) ]
    public async Task XmlErrorsKeepTheirPlace( string source, params string[] facts )
    {
        var error = Assert.ThrowsAny<XmlException>( () =>
        {
            using var reader = XmlReader.Create( new StringReader( source ) );
            while ( reader.Read() )
            {
                // The error stands somewhere in the text.
            }
        } );
        var latin = await ReasonAsync( error, "sr-Latn" );
        Assert.All( facts, fact => Assert.Contains( fact, latin ) );
        await RecognizedAsync( error );
    }

    [ Theory ]
    [ InlineData( "(" ) ]
    [ InlineData( ")" ) ]
    [ InlineData( "*" ) ]
    [ InlineData( "a**" ) ]
    [ InlineData( "[a" ) ]
    [ InlineData( "[z-a]" ) ]
    [ InlineData( @"[a-\d]" ) ]
    [ InlineData( "a{2,1}" ) ]
    [ InlineData( "a{99999999999}" ) ]
    [ InlineData( @"\" ) ]
    [ InlineData( @"\q" ) ]
    [ InlineData( @"\xg" ) ]
    [ InlineData( @"\p{Foo}" ) ]
    [ InlineData( @"\1" ) ]
    [ InlineData( @"\k<x>" ) ]
    [ InlineData( "(?<1a>x)" ) ]
    [ InlineData( "(?z)" ) ]
    public async Task PatternErrorsQuoteThePattern( string pattern )
    {
        var error = Assert.ThrowsAny<RegexParseException>( () => new Regex( pattern ) );
        await RecognizedAsync( error, $"„{pattern}”" );
        // The cause behind the position is translated as well.
        Assert.DoesNotContain( error.Message[ ( error.Message.IndexOf( ". ", pattern.Length, StringComparison.Ordinal ) + 2 ) .. ], await ReasonAsync( error, "sr-Latn" ) );
    }

    [ Fact ]
    public async Task EncodingAndTimeoutAreExplained()
    {
        await RecognizedAsync( Assert.Throws<DecoderFallbackException>( () => new UTF8Encoding( false, true ).GetString( [ 97, 255, 98 ] ) ), "[FF]", "1" );
        Regex slow = new( "(a+)+$", RegexOptions.None, TimeSpan.FromMilliseconds( 1 ) );
        await RecognizedAsync( Assert.Throws<RegexMatchTimeoutException>( () => slow.IsMatch( new string( 'a', 60 ) + "!" ) ) );
    }

    // A later .NET may word a reason in another way. The reader then sees it as the system states it, with the place that the
    // exception still names, and nothing fails.
    [ Theory ]
    [ InlineData( "Something {0} new } happened { to '" ) ]
    [ InlineData( "Invalid pattern without its parts" ) ]
    [ InlineData( "" ) ]
    public async Task InventedWordingFallsBack( string wording )
    {
        Exception[] errors =
        [
            Raised( new InvalidDataException( wording ) ), Raised( new IOException( wording ) ), Raised( new UnauthorizedAccessException( wording ) )
        ];
        foreach ( var error in errors )
        {
            Assert.Equal( "Sistem javlja (na engleskom): " + wording, await ReasonAsync( error, "sr-Latn" ) );
        }
        Assert.Equal( $"Sistem javlja (na engleskom): {wording} Red 7, položaj 3.", await ReasonAsync( Raised( new XmlException( wording, null, 7, 3 ) ), "sr-Latn" ) );
        return;

        static Exception Raised( Exception error )
        {
            error.Source = "System.Private.CoreLib";
            return error;
        }
    }

    // A reason that no entry knows stays whole behind words of the interface, and text of our own catalogs is left alone.
    [ Fact ]
    public async Task UnknownAndOwnReasonsStayWhole()
    {
        var unknown = Assert.ThrowsAny<ArgumentException>( () => Encoding.GetEncoding( "nema" ) );
        Assert.Equal( "Sistem javlja (na engleskom): " + unknown.Message, await ReasonAsync( unknown, "sr-Latn" ) );
        Assert.Equal( "Reported by the system: " + unknown.Message, await ReasonAsync( unknown, "en" ) );
        var own = Assert.ThrowsAny<InvalidDataException>( new Action( () => throw new InvalidDataException( BookModelErrors.AnXMLTagIsIncomplete ) ) );
        Assert.Equal( BookModelErrors.AnXMLTagIsIncomplete, await ReasonAsync( own, "sr-Latn" ) );
    }
}
