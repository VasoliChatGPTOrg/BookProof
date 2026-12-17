using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.DocumentSurfaces.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string ReplacementPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private static byte[] InterFont( string weight )
    {
        using var input = AssetLoader.Open( new Uri( $"avares://Avalonia.Fonts.Inter/Assets/Inter-{weight}.ttf" ) );
        using var output = new MemoryStream();
        input.CopyTo( output );
        return output.ToArray();
    }

    private void ResourceReplacementChecks()
    {
        Test( "The inspector previews committed images and fonts, and Replace swaps a revision image or font for a file of its format in one undoable step while Original resources stay read-only",
            () =>
        {
            var image = Convert.FromBase64String( GuiImagePng );
            var replacementImage = Convert.FromBase64String( ReplacementPng );
            var regular = InterFont( "Regular" );
            var bold = InterFont( "Bold" );

            var studio = OpenStudio( "edit" );
            var original = WithResources();
            var originalBytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, WithResources() ) );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            var inspection = Find<StackPanel>( studio, "StudioResourceInspection" );
            var details = Find<SelectableTextBlock>( studio, "StudioResourceDetails" );
            var preview = Find<Image>( studio, "StudioResourcePreview" );
            var previewStatus = Find<TextBlock>( studio, "StudioResourcePreviewStatus" );
            var replace = studio.Commands[ "replace-resource" ].Single();

            string? picked = null;
            string[]? offered = null;
            studio.Files.Pick = ( _, patterns ) =>
            {
                offered = patterns;
                return Task.FromResult( picked );
            };

            Inspect( BookSide.Revision, "images/cover.png" );
            Check( inspection.IsVisible && Previewed( 2, 3 ) && previewStatus.Text == UiText.Format( DocumentSurfacesText.ImagePixelSize, 2, 3 ) && replace.IsEnabled
                && details.Text!.Contains( "image/png", StringComparison.Ordinal ) && details.Text.Contains( EpubStructureText.ReplacementKeepsThePathReferencesAndManifestEntry, StringComparison.Ordinal ),
                "The inspector did not preview a replaceable revision image: " + previewStatus.Text );
            Inspect( BookSide.Revision, "fonts/body.ttf" );
            Check( preview is { IsVisible: true, Source: Bitmap }
                   && previewStatus.Text?.StartsWith( "Inter", StringComparison.Ordinal ) == true && previewStatus.Text.Contains( "400", StringComparison.Ordinal ) && replace.IsEnabled,
                "The inspector did not draw a sample with the committed font: " + previewStatus.Text );

            Inspect( BookSide.Original, "images/cover.png" );
            var committed = studio.Session.Project.After!;
            var version = studio.Session.ChangeVersion;
            Execute( studio, "replace-resource" );
            Check( !replace.IsEnabled && offered is null && details.Text!.Contains( EpubStructureText.OriginalResourcesAreReadOnly, StringComparison.Ordinal ) && studio.Session.ChangeVersion == version
                && studio.SearchCommandsFor( UiText.ReplaceTheSelectedImageOrFont ).Single( match => match.Id == "replace-resource" ).DisabledReason == EpubStructureText.OriginalResourcesAreReadOnly,
                "An Original resource was offered for replacement" );

            Inspect( BookSide.Revision, "images/cover.png" );
            byte[] corrupt = [ 137, 80, 78, 71, 13, 10, 26, 10, 0 ];
            File.WriteAllBytes( picked = Path.Combine( TempDirectory, "broken.png" ), corrupt );
            Execute( studio, "replace-resource" );
            Check( offered?.SequenceEqual( new[] { "*.png" } ) == true && ReferenceEquals( studio.Session.Project.After, committed ) && studio.Session.ChangeVersion == version
                && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.ResourceCouldNotBeReplaced, UiText.TheImageCannotBeDecoded ),
                "An unreadable image was not refused: " + studio.GlobalStatus.Text );

            File.WriteAllBytes( picked = Path.Combine( TempDirectory, "replacement.png" ), replacementImage );
            // #679. A change during the asynchronous read invalidates the editor's original target.
            studio.Files.ReadResource = ( _, _ ) =>
            {
                studio.Session.Touch();
                return Task.FromResult<ImmutableArray<byte>>( [ .. replacementImage ] );
            };
            Execute( studio, "replace-resource" );
            Check( studio.Session.ChangeVersion == version + 1 );
            Check( ReferenceEquals( studio.Session.Project.After, committed ) );
            Check( committed.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( image ) );
            studio.Files.ReadResource = null;

            Execute( studio, "replace-resource" );
            SettlePreview();
            var replaced = studio.Session.Project.After!;
            Check( replaced.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( replacementImage ) && replaced.Resources[ replaced.PackagePath! ].AsSpan().SequenceEqual( committed.Resources[ committed.PackagePath! ].AsSpan() )
                && studio.Session.Dirty && Previewed( 1, 1 ) && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.ResourceReplaced, "images/cover.png", replacementImage.Length ),
                "The image was not replaced at its path with the manifest kept: " + studio.GlobalStatus.Text );

            Inspect( BookSide.Revision, "fonts/body.ttf" );
            byte[] woff2 = [ .. "wOF2"u8, 0, 1 ];
            File.WriteAllBytes( picked = Path.Combine( TempDirectory, "body.woff2" ), woff2 );
            Execute( studio, "replace-resource" );
            var refusal = ErrorText.Format( EpubStructureErrors.TheReplacementFormatDiffersFromTheResource, "font/woff2", "fonts/body.ttf", "font/ttf" );
            Check( offered?.SequenceEqual( new[] { "*.ttf" } ) == true && studio.Session.Project.After!.Resources[ "fonts/body.ttf" ].AsSpan().SequenceEqual( regular )
                && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.ResourceCouldNotBeReplaced, refusal ),
                "A WOFF2 file was not refused for a TrueType resource: " + studio.GlobalStatus.Text );

            File.WriteAllBytes( picked = Path.Combine( TempDirectory, "bold.ttf" ), bold );
            Execute( studio, "replace-resource" );
            SettlePreview();
            Check( studio.Session.Project.After!.Resources[ "fonts/body.ttf" ].AsSpan().SequenceEqual( bold ) && previewStatus.Text?.Contains( "700", StringComparison.Ordinal ) == true,
                "The font was not replaced or its preview was not redrawn: " + previewStatus.Text );

            Execute( studio, "undo" );
            SettlePreview();
            Check( studio.Session.Project.After!.Resources[ "fonts/body.ttf" ].AsSpan().SequenceEqual( regular ) && previewStatus.Text?.Contains( "400", StringComparison.Ordinal ) == true,
                "Undo did not restore the font bytes and preview" );
            Execute( studio, "undo" );
            Inspect( BookSide.Revision, "images/cover.png" );
            Check( studio.Session.Project.After!.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( image ) && Previewed( 2, 3 ), "Undo did not restore the image bytes and preview" );
            Check( Preserved( original, originalBytes ) && Preserved( studio.Session.Project.Before!, originalBytes ), "Replacement changed the Original" );
            return;

            Book WithResources()
            {
                var book = Sample( "revision.epub" );
                book.Resources[ "images/cover.png" ] = [ .. image ];
                book.Resources[ "fonts/body.ttf" ] = [ .. regular ];
                return book;
            }

            void SettlePreview()
            {
                Dispatcher.UIThread.RunJobs();
                Pump( studio.ResourcePreviewTask );
                Dispatcher.UIThread.RunJobs();
            }

            void Inspect( BookSide side, string path )
            {
                tree.SelectedItem = TreeNodes( tree ).Single( node => node.Tag is ExplorerResource resource && resource.Side == side && resource.Path == path );
                SettlePreview();
            }

            bool Previewed( int width, int height ) => preview is { IsVisible: true, Source: Bitmap bitmap } && bitmap.PixelSize.Width == width && bitmap.PixelSize.Height == height;
        } );
    }
}
