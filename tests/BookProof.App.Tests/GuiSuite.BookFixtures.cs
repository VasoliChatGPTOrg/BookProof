using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

internal sealed partial class GuiSuite
{
    private StudioWindow OpenBooks( Book original, Book revision, string? screen = null )
    {
        var studio = screen is null ? OpenStudio() : OpenStudio( screen );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        return studio;
    }

    private StudioWindow OpenRevision( Book revision )
    {
        var studio = OpenStudio( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        return studio;
    }

    private void PlaceLinkBookCaret( StudioWindow studio, string mode, int offset )
    {
        Execute( studio, mode );
        if ( mode == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + offset, 0 );
            code.TextArea.Focus();
        }
        else
        {
            var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } ).Value;
            paragraph.OpenEditor( offset, offset );
        }
    }

    private static void RewriteProjectJson( string path, Action<JsonNode> edit )
    {
        using var zip = ZipFile.Open( path, ZipArchiveMode.Update );
        var entry = zip.GetEntry( "project.json" )!;
        JsonNode node;
        using ( var input = entry.Open() )
        {
            node = JsonNode.Parse( input )!;
        }

        edit( node );
        entry.Delete();
        using var output = zip.CreateEntry( "project.json" ).Open();
        output.Write( Encoding.UTF8.GetBytes( node.ToJsonString() ) );
    }
}
