using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ResourceReplacements()
    {
        await Test( "Binary images and fonts are recognized by their bytes and replaced at their own path in one undoable step, and other formats, resources and unchanged bytes are refused",
            async () =>
            {
                byte[] png = Convert.FromBase64String( "iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAEElEQVR4nGMwDi0HIgYUCgA9PgX7e7qCYAAAAABJRU5ErkJggg==" );
                byte[] otherPng = Convert.FromBase64String( "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==" );
                byte[] jpeg = [ 255, 216, 255, 224, 0, 16 ];
                byte[] trueType = [ 0, 1, 0, 0, 0, 12 ];
                byte[] woff2 = [ .. "wOF2"u8, 0, 1 ];
                byte[] webp = [ .. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8 ];
                Check( BinaryFormat.Extension( png ) == ".png" && BinaryFormat.Extension( jpeg ) == ".jpg" && BinaryFormat.Extension( "GIF89a"u8 ) == ".gif" && BinaryFormat.Extension( webp ) == ".webp"
                       && BinaryFormat.Extension( trueType ) == ".ttf" && BinaryFormat.Extension( "OTTO"u8 ) == ".otf" && BinaryFormat.Extension( "wOFF"u8 ) == ".woff" && BinaryFormat.Extension( woff2 ) == ".woff2"
                       && BinaryFormat.Extension( "<svg/>"u8 ) is null && BinaryFormat.ImageExtension( trueType ) is null && BinaryFormat.FontExtension( png ) is null,
                    "Image and font signatures were not recognized" );

                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                book.Resources[ "images/cover.png" ] = [ .. png ];
                book.Resources[ "fonts/body.ttf" ] = [ .. trueType ];
                book.Resources[ "images/logo.svg" ] = [ .. "<svg xmlns='http://www.w3.org/2000/svg'/>"u8 ];
                var package = book.Resources[ book.PackagePath! ];
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var image = book.GetResource( "images/cover.png" );
                Check( ResourceReplacement.CanReplace( image ) && ResourceReplacement.CanReplace( book.GetResource( "fonts/body.ttf" ) )
                                                               && !ResourceReplacement.CanReplace( book.GetResource( "images/logo.svg" ) ) && !ResourceReplacement.CanReplace( book.GetResource( "book.xhtml" ) )
                                                               && ResourceReplacement.FilePatterns( image ).SequenceEqual( new[] { "*.png" } ),
                    "Replacement was not limited to binary images and fonts of a recognized format" );

                foreach ( var ( path, replacement, refusal ) in new ( string, byte[], string )[]
                         {
                             ( "images/cover.png", jpeg, ErrorText.Format( ErrorText.TheReplacementFormatDiffersFromTheResource, "image/jpeg", "images/cover.png", "image/png" ) ),
                             ( "images/cover.png", [ 1, 2, 3 ], ErrorText.TheReplacementIsNotARecognizedImageOrFont ),
                             ( "images/cover.png", png, ErrorText.Format( ErrorText.TheReplacementHasTheSameBytesAs, "images/cover.png" ) ),
                             ( "fonts/body.ttf", woff2, ErrorText.Format( ErrorText.TheReplacementFormatDiffersFromTheResource, "font/woff2", "fonts/body.ttf", "font/ttf" ) ),
                             ( "images/logo.svg", png, ErrorText.Format( ErrorText.OnlyBinaryImagesAndFontsCanBeReplaced, "images/logo.svg", "image/svg+xml" ) )
                         } )
                {
                    var version = session.ChangeVersion;
                    var current = session.Project.After!.Resources[ path ];
                    string? message = null;
                    try
                    {
                        await session.ReplaceResourceAsync( path, [ .. replacement ] ).ConfigureAwait( false );
                    }
                    catch ( InvalidDataException error )
                    {
                        message = error.Message;
                    }

                    Check( message == refusal && session.ChangeVersion == version && session.Project.After!.Resources[ path ] == current, $"Replacing {path} was not refused as expected: {message}" );
                }

                await session.ReplaceResourceAsync( "images/cover.png", [ .. otherPng ] ).ConfigureAwait( false );
                await session.ReplaceResourceAsync( "fonts/body.ttf", [ 0, 1, 0, 0, 0, 13 ] ).ConfigureAwait( false );
                var replaced = session.Project.After!;
                Check( replaced.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( otherPng ) && replaced.Resources[ "fonts/body.ttf" ][ 5 ] == 13 && session.Dirty
                       && replaced.Resources[ replaced.PackagePath! ].AsSpan().SequenceEqual( package.AsSpan() ) && replaced.GetResource( "images/cover.png" ).MediaType == "image/png",
                    "A replacement did not keep its path, media type and manifest" );

                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.Resources[ "fonts/body.ttf" ].AsSpan().SequenceEqual( trueType ) && session.Project.After!.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( otherPng ),
                    "Undo did not restore only the latest replacement" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( png ), "Undo did not restore the previous image bytes" );
                await session.RedoAsync().ConfigureAwait( false );
                Check( session.Project.After!.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( otherPng ), "Redo did not repeat the replacement" );
            } ).ConfigureAwait( false );
    }
}
