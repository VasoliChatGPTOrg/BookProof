using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class MetricsTests
{
    private const string Origin = "src/BookProof.App/Localization/UiText";
    private const string Destination = "src/Feature/Localization/FeatureText";
    private const string Entry = """<root><data name="Open" xml:space="preserve"><value> A &amp; B </value><comment>Context</comment></data></root>""";

    private Task<string> MoveKey( int expected ) =>
        Run( expected, "dotnet", Tool, "move-catalog", Destination, "Feature.Localization", "Open" );

    // #649. A satellite conflict must fail before the neutral file or its typed callers change.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task ValidatesBothCatalogsBeforeWriting( bool duplicate )
    {
        var neutral = Write( Entry, Origin + ".resx" );
        Write( duplicate ? Entry : "<root/>", Origin + ".sr-Latn.resx" );
        if ( duplicate )
        {
            Write( Entry, Destination + ".sr-Latn.resx" );
        }
        var code = Write( "class View { string Caption => UiText.Open; }" );
        await MoveKey( 1 );
        Assert.Equal( Entry, await File.ReadAllTextAsync( neutral, TestContext.Current.CancellationToken ) );
        Assert.False( File.Exists( Path.Combine( _root.FullName, Destination + ".resx" ) ) );
        Assert.Contains( "UiText.Open", await File.ReadAllTextAsync( code, TestContext.Current.CancellationToken ) );
    }

    // #649. Move the typed references in inactive editions too. Comments, test strings and intermediates stay intact.
    [ Fact ]
    public async Task MovesOnlySelectedAccessorReferences()
    {
        var neutral = Write( Entry, Origin + ".resx" );
        Write( Entry.Replace( " A ", " Slovo " ), Origin + ".sr-Latn.resx" );
        const string example = """
            // UiText.Open
            class View
            {
                string Caption => UiText.Open;
                string Sample => "UiText.Open";
            #if OTHER
                string Alternate => UiText.Open;
            #endif
            }
            """;
        var file = Write( example );
        Write( "<Project />", "tests/Suite.csproj" );
        Write( "global using Feature.Localization;", "tests/GlobalUsings.cs" );
        var tests = Write( example, "tests/Suite.cs" );
        var generated = Write( example, "tests/obj/Generated.cs" );
        await MoveKey( 0 );
        var updated = example.Replace( "=> UiText.Open;", "=> FeatureText.Open;" );
        Assert.Equal( updated, await File.ReadAllTextAsync( tests, TestContext.Current.CancellationToken ) );
        Assert.Equal( "using Feature.Localization;\n" + updated, ( await File.ReadAllTextAsync( file, TestContext.Current.CancellationToken ) ).ReplaceLineEndings( "\n" ) );
        Assert.Equal( example, await File.ReadAllTextAsync( generated, TestContext.Current.CancellationToken ) );
        Assert.Empty( XElement.Load( neutral ).Elements( "data" ) );
        var entry = XElement.Load( Path.Combine( _root.FullName, Destination + ".sr-Latn.resx" ) ).Element( "data" )!;
        Assert.Equal( " Slovo & B ", entry.Element( "value" )!.Value );
        Assert.Equal( "Context", entry.Element( "comment" )!.Value );
    }
}
