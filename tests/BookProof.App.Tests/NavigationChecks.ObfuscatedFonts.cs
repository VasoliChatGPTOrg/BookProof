namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    // #706, all three criteria: the inspector called a font that Design and print draw with unreadable, because it took the bytes as the
    // container holds them (EPUB 3.3, section 4.4). #705, first criterion: its replacement stays obfuscated. The key is the SHA-1 of the
    // identifier of the sample book, computed with sha1sum.
    [ AvaloniaFact( DisplayName = "The inspector draws a sample of an obfuscated font once and of its replacement, and still calls a font unreadable that no identifier opens" ) ]
    public void InspectorPreviewsObfuscatedFonts()
    {
        const string font = "fonts/body.ttf", unopened = "fonts/other.ttf";
        var key = Convert.FromHexString( "cafa0d697f41a1ac114569e04cdd5c8ca5c11c63" );
        var regular = Obfuscated( InterFont( "Regular" ) );
        var bold = InterFont( "Bold" );
        var book = Sample( "revision.epub" );
        book.Resources[ font ] = regular;
        book.Resources[ unopened ] = [ .. regular.Select( value => ( byte ) ( value ^ 1 ) ) ];
        book.Resources[ "META-INF/encryption.xml" ] = [ .. "<encryption><EncryptedData><EncryptionMethod Algorithm='http://www.idpf.org/2008/embedding'/><CipherReference URI='fonts/body.ttf'/></EncryptedData><EncryptedData><EncryptionMethod Algorithm='http://www.idpf.org/2008/embedding'/><CipherReference URI='fonts/other.ttf'/></EncryptedData></encryption>"u8 ];

        var studio = OpenStudio( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        var preview = Find<Image>( studio, "StudioResourcePreview" );
        var status = Find<TextBlock>( studio, "StudioResourcePreviewStatus" );

        Inspect( font );
        var sample = preview.Source;
        Assert.True( preview.IsVisible && sample is not null && Describes( "400" ), "The inspector did not draw a sample with the obfuscated font: " + status.Text );
        Pump( studio.RefreshLiveAsync() );
        Settle( studio );
        Assert.Same( sample, preview.Source );
        Assert.Equal( regular, studio.Session.Project.After!.Resources[ font ] );

        var picked = Path.Combine( TempDirectory, "bold.ttf" );
        File.WriteAllBytes( picked, bold );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( picked );
        Execute( studio, "replace-resource" );
        Settle( studio );
        Assert.Equal( Obfuscated( bold ), studio.Session.Project.After!.Resources[ font ] );
        Assert.True( preview.IsVisible && Describes( "700" ), "The inspector did not draw a sample with the replacement: " + status.Text );

        Inspect( unopened );
        Assert.False( preview.IsVisible );
        Assert.Equal( DocumentSurfacesText.TheseBytesAreNotAReadableFont, status.Text );
        return;

        ImmutableArray<byte> Obfuscated( byte[] bytes ) => [ .. bytes.Select( ( value, index ) => index < 1040 ? ( byte ) ( value ^ key[ index % key.Length ] ) : value ) ];

        bool Describes( string weight ) => status.Text is { } text && text.StartsWith( "Inter", StringComparison.Ordinal ) && text.Contains( weight, StringComparison.Ordinal );

        void Inspect( string path )
        {
            tree.SelectedItem = TreeNodes( tree ).Single( node => node.Tag is ExplorerResource resource && resource.Path == path );
            Settle( studio );
        }
    }
}
