using System.Text.Json;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task BookDesignFileChecks()
    {
        // Issues #260 and #261: a book design imports and exports through a versioned file. Issue #498 (TD-51): the palette is
        // optional, and a null member or entry that the saved annotations forbid makes the file invalid.
        await Test( "Book design files round-trip a custom definition with relative sizes, author colors and an optional palette, and refuse other versions, bad palettes and null members or entries",
            async () =>
            {
                var ( book, _ ) = await ContentsSession().ConfigureAwait( false );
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
                await BookDesignFile.WriteAsync( custom, palette, path, [] ).ConfigureAwait( false );
                var ( design, readPalette ) = BookDesignFile.Parse( await File.ReadAllTextAsync( path ).ConfigureAwait( false ) );
                Check( design.Name == "Custom" && design.Id != custom.Id && JsonSerializer.Serialize( design.Styles ) == JsonSerializer.Serialize( BookThemes.Validate( custom ).Styles )
                       && readPalette is { Name: "Warm" } && readPalette.Colors.SequenceEqual( palette.Colors ),
                    "The design did not round-trip" );
                Check( design.Styles.Any( style => style.Properties.GetValueOrDefault( "font-size" ) == "1.2em" && style.Properties.GetValueOrDefault( "color" ) == "#7a2e1f" ),
                    "Relative sizes or author colors were rewritten" );
                Check( book.Resources.All( pair => before[ pair.Key ].SequenceEqual( pair.Value ) ), "Exporting changed the book" );
                Check( BookDesignFile.PreviewImport( book, design, readPalette ) is { CollidedName: null, Design.Name: "Custom" }, "A free name was changed" );
                var classic = design with
                {
                    Name = "Classic"
                };
                Check( BookDesignFile.PreviewImport( book, classic, null ) is { CollidedName: "Classic", Design.Name: "Classic (2)" }, "A built-in name collision was not renamed" );

                var json = await File.ReadAllTextAsync( path ).ConfigureAwait( false );

                Check( BookDesignFile.Parse( Edited( node => node.Remove( "palette" ) ) ) is ( { Name: "Custom" }, null ), "A design file without a palette was refused" );
                foreach ( var damaged in new[]
                         {
                             json.Replace( "\"version\": 1", "\"version\": 2" ),
                             json.Replace( "#1f5f7a", "blue" ),
                             "{}",
                             Edited( node => node[ "name" ] = null ),
                             Edited( node => node.Remove( "name" ) ),
                             Edited( node => node[ "styles" ]!.AsArray().Add( null ) ),
                             Edited( node => node[ "palette" ]![ "colors" ]![ 0 ] = null )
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
                return;

                string Edited( Action<System.Text.Json.Nodes.JsonObject> change )
                {
                    var node = System.Text.Json.Nodes.JsonNode.Parse( json )!.AsObject();
                    change( node );
                    return node.ToJsonString();
                }
            } ).ConfigureAwait( false );
    }
}
