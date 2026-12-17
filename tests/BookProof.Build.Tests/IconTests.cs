using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class IconTests
{
    // #667. Use the same .NET file-based generator as maintainers. Check mode must not rewrite assets.
    [ Fact ]
    public async Task CommittedAssetsMatchTheManifest() =>
        await Repository.RunAsync( Repository.Root, 0, "dotnet", "run", "--file", "scripts/GenerateIcons.cs", "--", "--check" );

    // #667. Preserve every theme, including both high contrast variants, at all review sizes.
    [ Theory ]
    [ InlineData( 16 ) ]
    [ InlineData( 20 ) ]
    [ InlineData( 24 ) ]
    public void SheetsShowEveryIcon( int size )
    {
        var folder = Repository.Source( "UI", "Assets/Icons" );
        var count = JsonElement.Parse( File.ReadAllBytes( Path.Combine( folder, "icons.json" ) ) ).GetProperty( "icons" ).GetArrayLength();
        var themes = JsonElement.Parse( File.ReadAllBytes( Path.Combine( folder, "themes.json" ) ) );
        foreach ( var required in new[] { "light", "dark", "high-contrast-light", "high-contrast-dark" } )
        {
            Assert.True( themes.TryGetProperty( required, out _ ), required );
        }
        var scale = string.Create( CultureInfo.InvariantCulture, $"scale({size / 24d:F4})" );
        foreach ( var theme in themes.EnumerateObject() )
        {
            var sheet = XDocument.Load( Path.Combine( Repository.Root, "docs", "design", "icons", $"contact-sheet-{theme.Name}.svg" ) );
            Assert.Equal( count, sheet.Descendants().Attributes( "transform" ).Count( transform => transform.Value.EndsWith( scale, StringComparison.Ordinal ) ) );
        }
    }
}
