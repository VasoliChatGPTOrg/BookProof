using System.Buffers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Vipl.BookProof.CodeMetrics;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class CatalogTests
{
    private static readonly Lazy<Dictionary<string, HashSet<string>>> Reads = new( ReadAccessors );

    // #649. A key needs a consumer in code, a registered command or a known composition rule.
    [ Theory, MemberData( nameof( CatalogNames ) ) ]
    public void EveryEntryHasAConsumer( string catalog )
    {
        var keys = Entries( Catalogs[ catalog ] + ".resx" ).Keys;
        var dynamicKeys = ( catalog switch
        {
            "ValidationErrors" => EnumKeys( "Validation", "InspectionRow.cs", "InspectionRule", "InspectionRule" ),
            "PrintSetupText" => PrintKeys(),
            "StarDictText" => DictionaryKeys(),
            "UiText" => LauncherKeys(),
            _ => []
        } ).ToArray();
        if ( catalog == "StarDictText" )
        {
            Assert.Equal( keys.Order(), dynamicKeys.Distinct().Order() );
        }
        var unused = keys.Except( dynamicKeys ).Except( Reads.Value[ catalog ] );
        if ( Interfaces.Contains( catalog ) )
        {
            unused = unused.Except( Commands.Value.Values.SelectMany( group => group ) );
        }
        Assert.Empty( unused.Order() );
    }

    private static Dictionary<string, HashSet<string>> ReadAccessors()
    {
        var reads = Catalogs.Keys.ToDictionary( name => name, _ => new HashSet<string>() );
        var catalogNames = SearchValues.Create( Catalogs.Keys.ToArray(), StringComparison.Ordinal );
        foreach ( var file in Repository.Files( "*.cs" ) )
        {
            var source = File.ReadAllText( file );
            if ( !source.AsSpan().ContainsAny( catalogNames ) )
                continue;
            var root = EditionSyntax.Parse( SourceText.From( source ) );
            var owner = Path.GetFileNameWithoutExtension( file );
            if ( Catalogs.TryGetValue( owner, out var path ) && file == path + ".cs" )
            {
                reads[ owner ].UnionWith( root.DescendantTokens().Select( token => token.ValueText ) );
            }
            foreach ( var access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>() )
            {
                if ( access.Expression is IdentifierNameSyntax identifier && reads.TryGetValue( identifier.Identifier.ValueText, out var keys ) )
                {
                    keys.Add( access.Name.Identifier.ValueText );
                }
            }
        }
        return reads;
    }

    private static IEnumerable<string> DictionaryKeys() => Repository.Parse( "Lexicon", "StarDictDictionary.cs" )
        .DescendantNodes().OfType<InvocationExpressionSyntax>().Where( call => call.Expression.ToString() == "StarDictText.Message" )
        .Select( call => KeyAt( call.ArgumentList.Arguments, 0 )! );

    private static IEnumerable<string> EnumKeys( string project, string file, string type, string prefix ) =>
        Repository.Parse( project, file ).DescendantNodes().OfType<EnumDeclarationSyntax>()
            .Single( declaration => declaration.Identifier.ValueText == type ).Members.Select( member => prefix + member.Identifier.ValueText );

    private static IEnumerable<string> LauncherKeys()
    {
        var launcher = File.ReadAllText( Path.Combine( Repository.Root, "scripts/packaging/macos-launcher.sh" ) );
        var placeholders = Regex.Matches( launcher, "@([A-Za-z][A-Za-z0-9]*)_[a-z]+@" ).Select( match => match.Groups[ 1 ].Value );
        var packager = File.ReadAllText( Path.Combine( Repository.Root, "tools/BookProof.Packaging/MacBundle.cs" ) );
        return placeholders.Concat( EditionSyntax.Parse( SourceText.From( packager ) ).DescendantNodes().OfType<LiteralExpressionSyntax>()
            .Select( literal => literal.Token.ValueText ).Where( value => value.StartsWith( "MacLaunch", StringComparison.Ordinal ) ) );
    }

    private static IEnumerable<string> PrintKeys()
    {
        foreach ( var category in EnumKeys( "PrintModel", "PrintSettings.cs", "PrintSettingCategory", "PrintSettingsCategory" ) )
        {
            yield return category;
        }
        var settings = JsonElement.Parse( File.ReadAllBytes( Repository.Source( "PrintModel", "PrintSettings.json" ) ) );
        foreach ( var row in settings.EnumerateArray() )
        {
            var label = "PrintSetting" + Title( row.GetProperty( "key" ).GetString()! );
            yield return label;
            if ( row.TryGetProperty( "help", out var help ) && help.GetBoolean() )
            {
                yield return label + "Help";
            }
            if ( !row.TryGetProperty( "choices", out var choices ) || row.TryGetProperty( "choicesAreNames", out var names ) && names.GetBoolean() )
                continue;
            foreach ( var choice in choices.EnumerateArray() )
            {
                yield return "PrintChoice" + string.Concat( choice.GetString()!.Split( '-' ).Select( Title ) );
            }
        }
        yield break;

        static string Title( string value ) => char.ToUpperInvariant( value[ 0 ] ) + value[ 1 .. ];
    }
}
