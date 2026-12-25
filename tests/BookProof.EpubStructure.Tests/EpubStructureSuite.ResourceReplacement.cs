using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubStructure.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.EpubStructure.Tests;

// #650 and #667. Preserve the original CoreSuite.ResourceReplacements cases and assertions with their owner.
public sealed partial class EpubStructureSuite
{
    private static byte[] CoverImage => Convert.FromBase64String( "iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAEElEQVR4nGMwDi0HIgYUCgA9PgX7e7qCYAAAAABJRU5ErkJggg==" );

    private static byte[] OtherImage => Convert.FromBase64String( "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==" );

    [ Fact( DisplayName = "Binary images and fonts are recognized by their bytes and replaced at their own path in one undoable step, and other formats, resources and unchanged bytes are refused" ) ]
    public async Task ValidatesBinaryReplacements()
    {
        var png = CoverImage;
        var otherPng = OtherImage;
        byte[] jpeg = [ 255, 216, 255, 224, 0, 16 ];
        byte[] trueType = [ 0, 1, 0, 0, 0, 12 ];
        byte[] woff2 = [ .. "wOF2"u8, 0, 1 ];
        byte[] webp = [ .. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8 ];
        Assert.True( BinaryFormat.Extension( png ) == ".png"
            && BinaryFormat.Extension( jpeg ) == ".jpg"
            && BinaryFormat.Extension( "GIF89a"u8 ) == ".gif"
            && BinaryFormat.Extension( webp ) == ".webp"
            && BinaryFormat.Extension( trueType ) == ".ttf"
            && BinaryFormat.Extension( "OTTO"u8 ) == ".otf"
            && BinaryFormat.Extension( "wOFF"u8 ) == ".woff"
            && BinaryFormat.Extension( woff2 ) == ".woff2"
            && BinaryFormat.Extension( "<svg/>"u8 ) is null
            && BinaryFormat.ImageExtension( trueType ) is null
            && BinaryFormat.FontExtension( png ) is null,
            "Image and font signatures were not recognized" );
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        book.Resources[ "images/cover.png" ] = [ .. png ];
        book.Resources[ "fonts/body.ttf" ] = [ .. trueType ];
        book.Resources[ "images/logo.svg" ] = [ .. "<svg xmlns='http://www.w3.org/2000/svg'/>"u8 ];
        var package = book.Resources[ book.PackagePath! ];
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var image = book.GetResource( "images/cover.png" );
        Assert.True( ResourceReplacement.CanReplace( image )
            && ResourceReplacement.CanReplace( book.GetResource( "fonts/body.ttf" ) )
            && !ResourceReplacement.CanReplace( book.GetResource( "images/logo.svg" ) )
            && !ResourceReplacement.CanReplace( book.GetResource( "book.xhtml" ) )
            && ResourceReplacement.FilePatterns( image ).SequenceEqual( new[] { "*.png" } ),
            "Replacement was not limited to binary images and fonts of a recognized format" );
        foreach ( var ( path, replacement, refusal ) in new[]
        {
            ( "images/cover.png", jpeg, ErrorText.Format( EpubStructureErrors.TheReplacementFormatDiffersFromTheResource, "image/jpeg", "images/cover.png", "image/png" ) ),
            ( "images/cover.png", [ 1, 2, 3 ], EpubStructureErrors.TheReplacementIsNotARecognizedImageOrFont ),
            ( "images/cover.png", png, ErrorText.Format( EpubStructureErrors.TheReplacementHasTheSameBytesAs, "images/cover.png" ) ),
            ( "fonts/body.ttf", woff2, ErrorText.Format( EpubStructureErrors.TheReplacementFormatDiffersFromTheResource, "font/woff2", "fonts/body.ttf", "font/ttf" ) ),
            ( "images/logo.svg", png, ErrorText.Format( EpubStructureErrors.OnlyBinaryImagesAndFontsCanBeReplaced, "images/logo.svg", "image/svg+xml" ) )
        }

        )
        {
            var version = session.ChangeVersion;
            var current = session.Project.After!.Resources[ path ];
            string? message = null;
            try
            {
                await session.ReplaceResourceAsync( path, [ .. replacement ], ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException error )
            {
                message = error.Message;
            }

            Assert.True( message == refusal
                && session.ChangeVersion == version
                && session.Project.After!.Resources[ path ] == current, $"Replacing {path} was not refused as expected: {message}" );
        }

        await session.ReplaceResourceAsync( "images/cover.png", [ .. otherPng ], ct: TestContext.Current.CancellationToken );
        await session.ReplaceResourceAsync( "fonts/body.ttf", [ 0, 1, 0, 0, 0, 13 ], ct: TestContext.Current.CancellationToken );
        var replaced = session.Project.After!;
        Assert.True( replaced.Resources[ "images/cover.png" ].AsSpan().SequenceEqual( otherPng )
            && replaced.Resources[ "fonts/body.ttf" ][ 5 ] == 13
            && session.Dirty
            && replaced.Resources[ replaced.PackagePath! ].AsSpan().SequenceEqual( package.AsSpan() )
            && replaced.GetResource( "images/cover.png" ).MediaType == "image/png",
            "A replacement did not keep its path, media type and manifest" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( trueType, session.Project.After!.Resources[ "fonts/body.ttf" ] );
        Assert.Equal( otherPng, session.Project.After.Resources[ "images/cover.png" ] );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( png, session.Project.After!.Resources[ "images/cover.png" ] );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( otherPng, session.Project.After!.Resources[ "images/cover.png" ] );
    }

    // Issue #705, first and fourth criterion ("a replaced font is obfuscated like the one before it", "Each edit stays one undoable step, and
    // Undo returns the bytes of the font, the package and encryption.xml"). The masks are the SHA-1 of the identifiers, computed with sha1sum.
    [ Fact( DisplayName = "An obfuscated font is replaced by a plain file, stays obfuscated for the identifier of the book when that changes, and goes back with Undo" ) ]
    public async Task ReplacesObfuscatedFonts()
    {
        const string font = "fonts/body.ttf", encryption = "META-INF/encryption.xml";
        const string sampleKey = "cafa0d697f41a1ac114569e04cdd5c8ca5c11c63", numberKey = "fd99bb2f10e47349db0213141533aa9f5a2930eb";
        var token = TestContext.Current.CancellationToken;
        byte[] first = [ 0, 1, 0, 0, 0, 12 ], second = [ 0, 1, 0, 0, 0, 13 ];
        var book = await LoadSourceSample( "revision.epub", token );
        book.Resources[ font ] = Masked( first, sampleKey );
        book.Resources[ encryption ] = [ .. "<encryption xmlns='urn:oasis:names:tc:opendocument:xmlns:container'><EncryptedData xmlns='http://www.w3.org/2001/04/xmlenc#'><EncryptionMethod Algorithm='http://www.idpf.org/2008/embedding'/><CipherData><CipherReference URI='fonts/body.ttf'/></CipherData></EncryptedData></encryption>"u8 ];
        var before = book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var refusal = await Assert.ThrowsAsync<InvalidDataException>( () => session.ReplaceResourceAsync( font, [ .. first ], token ) );
        Assert.Equal( ErrorText.Format( EpubStructureErrors.TheReplacementHasTheSameBytesAs, font ), refusal.Message );

        await session.ReplaceResourceAsync( font, [ .. second ], token );
        Assert.Equal( Masked( second, sampleKey ), session.Project.After!.Resources[ font ] );
        await session.EditMetadataAsync( PackageMetadata.Read( session.Project.After ) with
        {
            Identifier = "urn:isbn:9788675601586"
        }, token );
        Assert.Equal( Masked( second, numberKey ), session.Project.After!.Resources[ font ] );
        Assert.Equal( before[ encryption ], session.Project.After.Resources[ encryption ] );

        await session.UndoAsync( ct: token );
        Assert.Equal( Masked( second, sampleKey ), session.Project.After!.Resources[ font ] );
        await session.UndoAsync( ct: token );
        Assert.Equal( before, session.Project.After!.Resources.ToDictionary( pair => pair.Key, pair => pair.Value ) );
        return;

        static ImmutableArray<byte> Masked( byte[] bytes, string key ) => [ .. bytes.Zip( Convert.FromHexString( key ), ( value, mask ) => ( byte ) ( value ^ mask ) ) ];
    }

    // ef8e9f834, #679 (67ad232f5) and #646. The command replaces the file that the inspector shows. It refuses a file of the Original and
    // a text file, and it writes nothing once the project or the shown file changed while the reader chose a file or it was read.
    [ Fact( DisplayName = "The inspected image is replaced only while it is still shown in an unchanged book" ) ]
    public Task ReplacesInspectedResources() => WithRevision( async ( view, session ) =>
    {
        const string cover = "images/cover.png";
        session.SetBook( BookSide.Original, await Illustrated() );
        session.SetBook( BookSide.Revision, await Illustrated() );
        FileHost host = new( session, view );
        var editor = host.Editor;
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        editor.RegisterResources( router );
        await Refuse( EpubStructureText.SelectARevisionImageOrFontInBookToReplaceIt );
        Inspect( BookSide.Original, cover, EpubStructureText.OriginalResourcesAreReadOnly );
        await Refuse( EpubStructureText.OriginalResourcesAreReadOnly );
        Inspect( BookSide.Revision, First, EpubStructureText.OnlyBinaryImagesAndFontsCanBeReplaced );
        await Refuse( EpubStructureText.OnlyBinaryImagesAndFontsCanBeReplaced );
        Inspect( BookSide.Revision, cover, null );
        var committed = session.Project.After!;

        host.Pick = () => null;
        Assert.Empty( await Replace() );
        host.Pick = () => "other.png";
        host.Read = () =>
        {
            session.Touch();
            return OtherImage;
        };
        Assert.Empty( await Replace() );
        host.Read = () =>
        {
            editor.InspectResource( new( BookSide.Revision, First ), false );
            return OtherImage;
        };
        Assert.Equal( [ Shown( BookSide.Revision, First, EpubStructureText.OnlyBinaryImagesAndFontsCanBeReplaced, false ) ], await Replace() );
        Assert.Same( committed, session.Project.After );

        Inspect( BookSide.Revision, cover, null );
        host.Read = () => [ 1, 2, 3 ];
        Assert.Equal( [ $"{host.BookTitle}: {EpubStructureText.ResourceCouldNotBeReplaced}" ], await Replace() );
        Assert.Same( committed, session.Project.After );
        host.Read = () => OtherImage;
        Assert.Equal( [ "refresh", ControlsText.Format( EpubStructureText.ResourceReplaced, cover, OtherImage.Length ), Shown( BookSide.Revision, cover, null, false ) ], await Replace() );
        Assert.Equal( OtherImage, session.Project.After!.Resources[ cover ] );
        Assert.Equal( 1, session.HistoryCount );

        editor.InspectResource( new( BookSide.Revision, "images/gone.png" ) );
        Assert.Equal( [ "hide" ], host.Shown() );
        editor.LeaveResource();
        await Refuse( EpubStructureText.SelectARevisionImageOrFontInBookToReplaceIt );
        return;

        async Task Refuse( string reason )
        {
            Assert.Equal( reason, await router.ExecuteAsync( PackageCommands.Resources.Single().Id ) );
            Assert.Empty( host.Shown() );
        }

        async Task<string[]> Replace()
        {
            Assert.Null( await router.ExecuteAsync( PackageCommands.Resources.Single().Id ) );
            return host.Shown();
        }

        void Inspect( BookSide side, string path, string? unavailable )
        {
            editor.InspectResource( new( side, path ) );
            Assert.Equal( [ Shown( side, path, unavailable, true ) ], host.Shown() );
        }

        static string Shown( BookSide side, string path, string? unavailable, bool reveal ) => $"show {side} {path} {unavailable} {reveal}";

        static async Task<Book> Illustrated()
        {
            var book = await TwoChapters();
            book.Resources[ cover ] = [ .. CoverImage ];
            return book;
        }
    } );
}
