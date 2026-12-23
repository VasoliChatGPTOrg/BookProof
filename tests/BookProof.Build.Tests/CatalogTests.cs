using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class CatalogTests
{
    private const string Latin = "sr-Latn";
    private const string Cyrillic = "sr-Cyrl";
    private static readonly string[] Resources = [ .. Repository.Files( "*.resx" )
        .Where( file => Path.GetRelativePath( Repository.Root, file ).Split( Path.DirectorySeparatorChar )[ 0 ] == "src" ) ];
    private static readonly Dictionary<string, string> Catalogs = Resources.Where( file => !Path.GetFileNameWithoutExtension( file ).Contains( '.' ) )
        .ToDictionary( file => Path.GetFileNameWithoutExtension( file ), file => file[ .. ^ 5 ] );
    private static readonly string[] Cultures = [ .. Resources
        .Select( Path.GetFileNameWithoutExtension )
        .Select( name => name!.Split( '.', 2 ) )
        .Where( parts => parts.Length == 2 )
        .Select( parts => parts[ 1 ] )
        .Distinct()
        .Order( StringComparer.Ordinal ) ];

    public static TheoryData<string> CatalogNames => [ .. Catalogs.Keys.Order( StringComparer.Ordinal ) ];

    private static Dictionary<string, string> Entries( string path ) => XElement.Load( path ).Elements( "data" )
        .ToDictionary( entry => entry.Attribute( "name" )!.Value, entry => entry.Element( "value" )?.Value ?? "" );

    private static bool Generated( string file ) => File.ReadAllText( file ).Take( 300 ).ToArray().AsSpan().Contains( "<!-- Generated from ", StringComparison.Ordinal );

    // #521. No silent fallback, including for new regional or private-use language tags.
    [ Fact ]
    public void AllModulesShipTheSameCultures()
    {
        Assert.Contains( Latin, Cultures );
        Assert.Contains( Cyrillic, Cultures );
        Assert.NotEmpty( Catalogs );
        var expected = Catalogs.Values.Select( path => path + ".resx" ).ToHashSet();
        foreach ( var culture in Cultures )
        {
            // #521: .NET drops a private-use part, so la-x-classic would load as la; its catalogs carry the variant la-CLASSIC.
            Assert.Matches( @"^[a-z]{2,3}(?:-[A-Z][a-z]{3})?(?:-(?:[A-Z]{2}|\d{3}))?(?:-[A-Z0-9]{5,8})?$", culture );
            var files = Catalogs.Values.Select( path => $"{path}.{culture}.resx" ).ToArray();
            expected.UnionWith( files );
            var generated = Assert.Single( files.Select( Generated ).Distinct() );
            if ( culture == Cyrillic )
            {
                Assert.True( generated );
            }
        }
        Assert.Equal( expected.Order( StringComparer.Ordinal ), Resources.Order( StringComparer.Ordinal ) );
    }

    [ GeneratedRegex( @"\b(?:Ctrl|Cmd|Alt)\+\w|Ctrl/Cmd" ) ]
    private static partial Regex HardcodedShortcut();

    // #521 and #626. Ask the real formatter for the argument occurrences, including repeated and aligned items.
    private sealed class Arguments : IFormatProvider, ICustomFormatter
    {
        private readonly List<int> _indices = [];

        public object? GetFormat( Type? formatType ) => formatType == typeof( ICustomFormatter ) ? this : null;

        public string Format( string? format, object? arg, IFormatProvider? formatProvider )
        {
            _indices.Add( ( int ) arg! );
            return "";
        }

        internal static int[] Of( string value )
        {
            var template = CompositeFormat.Parse( value );
            if ( template.MinimumArgumentCount == 0 )
                return [];
            var reader = new Arguments();
            var values = Enumerable.Range( 0, template.MinimumArgumentCount ).Cast<object>().ToArray();
            _ = string.Format( reader, template, values );
            return [ .. reader._indices.Order() ];
        }
    }

    // #521. Each catalog gets an independent TRX result, including the non-UI domain catalogs.
    [ Theory ]
    [ MemberData( nameof( CatalogNames ) ) ]
    public void SatellitesPreserveKeysTextAndArguments( string catalog )
    {
        var path = Catalogs[ catalog ];
        var english = Entries( path + ".resx" );
        Assert.NotEmpty( english );
        var arguments = english.ToDictionary( pair => pair.Key, pair => Arguments.Of( pair.Value ) );
        foreach ( var ( key, value ) in english )
        {
            Assert.DoesNotMatch( HardcodedShortcut(), value );
            if ( key.Length > 8 && key == value )
            {
                Assert.DoesNotMatch( "^(?:[A-Z][a-z]+){2,}$", value );
            }
        }
        foreach ( var culture in Cultures )
        {
            var file = $"{path}.{culture}.resx";
            var translations = Entries( file );
            Assert.Equal( english.Keys.Order( StringComparer.Ordinal ), translations.Keys.Order( StringComparer.Ordinal ) );
            if ( culture == Latin || !Generated( file ) )
            {
                Assert.True( translations.Count( pair => pair.Value == english[ pair.Key ] ) <= english.Count * 0.12, file );
            }
            foreach ( var ( key, value ) in translations )
            {
                Assert.Equal( string.IsNullOrWhiteSpace( english[ key ] ), string.IsNullOrWhiteSpace( value ) );
                Assert.True( arguments[ key ].SequenceEqual( Arguments.Of( value ) ), $"{culture} {key}" );
                Assert.DoesNotMatch( HardcodedShortcut(), value );
                if ( culture == Latin && key != "SerbianCyrillicLanguageName" )
                {
                    Assert.DoesNotMatch( "[Ѐ-ӿ]", value );
                }
            }
        }
    }

    // #626. Build 828 failed at runtime when page-map tokens were passed as composite format items.
    [ Theory ]
    [ InlineData( "odd header = {section}" ) ]
    [ InlineData( "a } b" ) ]
    [ InlineData( "{0" ) ]
    [ InlineData( "{0:{1}}" ) ]
    [ InlineData( "{-1}" ) ]
    [ InlineData( "{0,}" ) ]
    [ InlineData( "{ 0}" ) ]
    public void InvalidCompositeFormatsAreRejected( string value ) =>
        Assert.Throws<FormatException>( () => Arguments.Of( value ) );

    // #626. Preserve escaped literal placeholders and argument multiplicity in every page-map help text.
    [ Fact ]
    public void PageMapTokensSurviveFormatting()
    {
        Assert.Equal( [ 0, 1, 2, 2 ], Arguments.Of( "{{page}} {1:N0} {0,-4:0.0} {2 , 3} {2:yyyy-MM-dd HH:mm} }}" ) );
        foreach ( var culture in Cultures.Select( culture => "." + culture ).Prepend( "" ) )
        {
            var help = Entries( Catalogs[ "PrintSetupText" ] + culture + ".resx" )[ "PrintSettingPageMapHelp" ];
            foreach ( var name in new[]
            {
                "section", "title", "page", "physical", "historical"
            } )
            {
                Assert.Contains( "{{" + name + "}}", help );
            }
        }
    }
}
