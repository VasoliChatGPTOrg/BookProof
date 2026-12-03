using System.Text.Json;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task BookDesignFileChecks()
    {
        await Test( "Book design files round-trip a custom definition with relative sizes, author colors and a palette, and refuse other versions and bad palettes",
            async () =>
        {
            var ( book, _ ) = await ContentsSession();
            var captured = BookThemes.Capture( book, "Custom" );
            var first = captured.Styles[ 0 ];
            var custom = captured with
            {
                Styles = [ first with
                {
                    Properties = first.Properties.SetItem( "font-size", "1.2em" ).SetItem( "color", "#7a2e1f" )
                }, .. captured.Styles.Skip( 1 ) ]
            };
            BookDesignPalette palette = new( "Warm", [ "#f5ead8", "#48392e", "#7a2e1f", "#b5651d", "#1f5f7a" ] );
            var before = book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
            var folder = Directory.CreateTempSubdirectory( "bookproof-design" ).FullName;
            var path = Path.Combine( folder, "custom.bpdesign" );
            await BookDesignFile.WriteAsync( custom, palette, path, [] );
            var ( design, readPalette ) = BookDesignFile.Parse( File.ReadAllText( path ) );
            Check( design.Name == "Custom" && design.Id != custom.Id && JsonSerializer.Serialize( design.Styles ) == JsonSerializer.Serialize( BookThemes.Validate( custom ).Styles )
                && readPalette is { Name: "Warm" } && readPalette.Colors.SequenceEqual( palette.Colors ),
                "The design did not round-trip" );
            Check( design.Styles.Any( style => style.Properties.GetValueOrDefault( "font-size" ) == "1.2em" && style.Properties.GetValueOrDefault( "color" ) == "#7a2e1f" ),
                "Relative sizes or author colors were rewritten" );
            Check( book.Resources.All( pair => before[ pair.Key ].SequenceEqual( pair.Value ) ), "Exporting changed the book" );
            Check( BookDesignFile.PreviewImport( book, design, readPalette ) is { CollidedName: null } fresh && fresh.Design.Name == "Custom", "A free name was changed" );
            var classic = design with
            {
                Name = "Classic"
            };
            Check( BookDesignFile.PreviewImport( book, classic, null ) is { CollidedName: "Classic" } numbered && numbered.Design.Name == "Classic (2)", "A built-in name collision was not renamed" );

            var json = File.ReadAllText( path );
            foreach ( var damaged in new[]
            {
                json.Replace( "\"version\": 1", "\"version\": 2" ), json.Replace( "#1f5f7a", "blue" ), "{}"
            } )
            {
                var refused = false;
                try
                {
                    BookDesignFile.Parse( damaged );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused, "A damaged design file was accepted: " + damaged[ .. Math.Min( 40, damaged.Length ) ] );
            }

            Directory.Delete( folder, true );
        } );
    }
}
