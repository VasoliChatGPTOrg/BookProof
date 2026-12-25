using System.Globalization;
using System.IO.Compression;
using Vipl.BookProof.Preferences;
using Xunit;

namespace Vipl.BookProof.Tests;

/// <summary>#521: the application carries 70 languages as one archive, which every catalog asks for its texts.</summary>
public sealed class InterfaceLanguageFilesTests
{
    // #521: an entry comes from the culture's own file, then from the file of its parent, and otherwise from the resources, which
    // null stands for. "Preserve ... newline semantics": a line break, a tab and a backslash survive the one-line form.
    [ Fact ]
    public void EntriesComeFromTheNearestLanguage()
    {
        const string text = "a\nb\tc \\n; %3b $(x)";
        using MemoryStream archive = new();
        using ( ZipArchive files = new( archive, ZipArchiveMode.Create, leaveOpen: true ) )
        {
            Add( files, "la.txt", InterfaceLanguageText.Line( "One", "Open", text ) + InterfaceLanguageText.Line( "One", "Close", "Claude" ) );
            Add( files, "la-CLASSIC.txt", InterfaceLanguageText.Line( "One", "Close", "CLAVDE" ) );
            Add( files, "zh-Hans.txt", InterfaceLanguageText.Line( "One", "Close", "关闭" ) );
        }
        InterfaceLanguageFiles.Install( () => new MemoryStream( archive.ToArray() ) );
        var find = Assert.IsType<Func<CultureInfo, string, string, string?>>( AppContext.GetData( "BookProof.InterfaceTexts" ) );

        Assert.Equal( [ "la", "la-CLASSIC", "zh-Hans" ], InterfaceLanguageFiles.Cultures.Order( StringComparer.Ordinal ) );
        Assert.Equal( text, find( CultureInfo.GetCultureInfo( "la-VA" ), "One", "Open" ) );
        Assert.Equal( "关闭", find( CultureInfo.GetCultureInfo( "zh-CN" ), "One", "Close" ) );
        Assert.Null( find( CultureInfo.GetCultureInfo( "la" ), "Two", "Open" ) );
        Assert.Null( find( CultureInfo.InvariantCulture, "One", "Open" ) );
        Assert.True( InterfaceLanguageFiles.Holds( "la", "One" ) );
        Assert.False( InterfaceLanguageFiles.Holds( "la", "On" ) );

        // #675, Windows demo 2669: a system that rejects la-CLASSIC runs Classical Latin in the culture la.
        Assert.Equal( "Claude", find( CultureInfo.GetCultureInfo( "la" ), "One", "Close" ) );
        InterfaceLanguageFiles.Show( InterfaceLocales.Find( "la-x-classic" )!, CultureInfo.GetCultureInfo( "la" ) );
        Assert.Equal( "CLAVDE", find( CultureInfo.GetCultureInfo( "la" ), "One", "Close" ) );
    }

    // #675, Windows demo 2669: a name the system rejects falls back to the language, so the choice is still usable.
    [ Fact ]
    public void RejectedCultureNameFallsBackToItsLanguage() =>
        Assert.Equal( "la", ( InterfaceLocales.English with
        {
            Catalog = "la-!"
        } ).InterfaceCulture.Name );

    private static void Add( ZipArchive archive, string name, string text )
    {
        using StreamWriter writer = new( archive.CreateEntry( name ).Open() );
        writer.Write( text );
    }
}
