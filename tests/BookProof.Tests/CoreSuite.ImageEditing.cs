using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string ImagePng = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAEElEQVR4nGMwDi0HIgYUCgA9PgX7e7qCYAAAAABJRU5ErkJggg==";

    private async Task ImageEditing()
    {
        await Test( "Image import registers one safe resource and unique manifest identity with separate draft and image Undo checkpoints",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var book = session.Project.After!;
                var package = XDocument.Parse( Book.Decode( book.Resources[ book.PackagePath! ] ) );
                package.Descendants().First( element => element.Name.LocalName == "title" ).SetAttributeValue( "id", "bookproof-image" );
                book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
                var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var metadata = book.Metadata;
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var source = buffer.Draft;
                session.UpdateDraft( buffer, source + "<!-- preceding draft -->" );
                var pending = buffer.Draft;
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                session.UpdateDraft( other, other.Draft + "<!-- other draft -->" );
                var otherDraft = other.Draft;
                var asset = ImageAsset.Create( "../../photo.png", Convert.FromBase64String( ImagePng ) );
                var caret = pending.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
                var result = await session.ImportImageAsync( buffer, caret, caret, new( "", "A diagram", 20, 30, "Scene & detail" ), asset ).ConfigureAwait( false );
                var edited = session.Project.After!;
                var xml = XDocument.Parse( result.Text );
                var image = xml.Descendants().Single( element => element.Name.LocalName == "img" );
                var imagePath = Book.ResolvePath( buffer.Path, image.Attribute( "src" )!.Value );
                Check( imagePath == "images/photo.png" && edited.Resources[ imagePath ].SequenceEqual( asset.Bytes ) );
                Check( image.Attribute( "alt" )?.Value == "A diagram" && image.Attribute( "title" )?.Value == "Scene & detail" );
                Check( image.Attribute( "width" )?.Value == "20" && image.Attribute( "height" )?.Value == "30" );
                package = XDocument.Parse( Book.Decode( edited.Resources[ edited.PackagePath! ] ) );
                var entry = package.Descendants().Single( element => ( string? ) element.Attribute( "href" ) == imagePath );
                Check( entry.Attribute( "media-type" )?.Value == "image/png" && entry.Attribute( "id" )?.Value != "bookproof-image" );
                Check( !session.HasDrafts && buffer.Draft == result.Text && other.Draft == otherDraft );
                Check( edited.Metadata.SequenceEqual( metadata ) );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft == pending && other.Draft == otherDraft && !session.Project.After!.Resources.ContainsKey( imagePath ) );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft == source && session.Project.After!.Resources[ other.Path ].SequenceEqual( baseline[ other.Path ] ) );
                await session.RedoAsync().ConfigureAwait( false );
                await session.RedoAsync().ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "image.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reloaded.Resources[ imagePath ].SequenceEqual( asset.Bytes ) && reloaded.GetDocumentSource( buffer.Path ) == result.Text );
                Check( baseline.Where( item => item.Key != buffer.Path && item.Key != other.Path && item.Key != book.PackagePath ).All( item => reloaded.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
            } ).ConfigureAwait( false );

        await Test( "Repeated image filenames never replace existing bytes or duplicate manifest IDs",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var asset = ImageAsset.Create( "photo.png", Convert.FromBase64String( ImagePng ) );
                foreach ( var offset in new[] { 5, 1 } )
                {
                    var caret = buffer.Draft.IndexOf( "Alpha", StringComparison.Ordinal ) + offset;
                    await session.ImportImageAsync( buffer, caret, caret, new( "", "Image" ), asset ).ConfigureAwait( false );
                }
                var book = session.Project.After!;
                Check( book.Resources[ "images/photo.png" ].SequenceEqual( asset.Bytes ) && book.Resources[ "images/photo-2.png" ].SequenceEqual( asset.Bytes ) );
                var package = XDocument.Parse( Book.Decode( book.Resources[ book.PackagePath! ] ) );
                var ids = package.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).ToArray();
                Check( ids.Distinct().Count() == ids.Length );
                Check( XDocument.Parse( buffer.Draft ).Descendants().Count( element => element.Name.LocalName == "img" ) == 2 );
            } ).ConfigureAwait( false );

        await Test( "Image attribute edits preserve IDs classes inline source and explicit decorative alternative text",
            () =>
            {
                var source = XhtmlSource( "<p><img id='art' class='author' src='images/photo.png' alt='Old' width='4' height='5' title='Old title'/> exact <em>text</em></p>" );
                var resource = new BookResource( "images/photo.png", ResourceGroup.Images, "image/png", 10, null, false, false );
                var start = source.IndexOf( "<img", StringComparison.Ordinal );
                var end = source.IndexOf( "/> exact", StringComparison.Ordinal ) + 2;
                var request = new ImageEdit( resource.Path, "", 20, null, "A & <scene>" );
                var result = SourceImages.Apply( source, end, start, request, resource, "book.xhtml", new() );
                var image = XDocument.Parse( result.Text ).Descendants().Single( element => element.Name.LocalName == "img" );
                Check( image.Attribute( "id" )?.Value == "art" && image.Attribute( "class" )?.Value == "author" );
                Check( image.Attribute( "alt" )?.Value == "" && image.Attribute( "height" ) is null );
                Check( image.Attribute( "width" )?.Value == "20" && image.Attribute( "title" )?.Value == request.Description );
                Check( result.Text.EndsWith( source[ end .. ], StringComparison.Ordinal ) && result.Anchor > result.Active );
                Check( SourceImages.Describe( result.Text, result.Active, result.Active ).Existing );
                SourceRejected( () => SourceImages.Apply( source, start, start, request with
                {
                    Width = 0
                }, resource, "book.xhtml", new() ) );
                SourceRejected( () => SourceImages.Apply( source, start, start, request, resource, "book.xhtml", new()
                {
                    AllowedElements = ValidationProfile.Set( [] )
                } ) );
                SourceRejected( () => SourceImages.Apply( source, 0, 0, request, resource, "book.xhtml", new() ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Invalid drafts and profile refusal leave imports resources and history unchanged",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var book = session.Project.After!;
                var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                session.UpdateDraft( other, "<html" );
                var asset = ImageAsset.Create( "photo.png", Convert.FromBase64String( ImagePng ) );
                var caret = buffer.Draft.IndexOf( "Alpha", StringComparison.Ordinal );
                var rejected = false;
                try
                {
                    await session.ImportImageAsync( buffer, caret, caret, new( "", "Image" ), asset ).ConfigureAwait( false );
                }
                catch ( BookOperationRefusedException )
                {
                    rejected = true;
                }
                Check( rejected && other.Draft == "<html" && session.HistoryCount == 0 );
                Check( ReferenceEquals( book, session.Project.After ) && baseline.All( entry => book.Resources[ entry.Key ] == entry.Value ) );
                session.UpdateDraft( other, other.Baseline );
                session.ChangeValidationProfile( session.Project.Profile with
                {
                    AllowedElements = ValidationProfile.Set( [] )
                } );
                rejected = false;
                try
                {
                    await session.ImportImageAsync( buffer, caret, caret, new( "", "Image" ), asset ).ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected && session.HistoryCount == 0 && book.Resources.Count == baseline.Count );
                Check( ReferenceEquals( book, session.Project.After ) && baseline.All( entry => book.Resources[ entry.Key ] == entry.Value ) );
            } ).ConfigureAwait( false );

        await Test( "Image removal refuses linked IDs and preserves shared resources and captions",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var asset = ImageAsset.Create( "diagram.png", Convert.FromBase64String( ImagePng ) );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var selection = buffer.Draft.IndexOf( "Alpha", StringComparison.Ordinal );
                await session.ImportImageAsync( buffer, selection, selection, new( "", "Diagram" ), asset ).ConfigureAwait( false );
                const string assetPath = "images/diagram.png";
                var reference = SourceNavigation.Relative( buffer.Path, assetPath );
                var xhtml = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Image</title></head><body>"
                            + $"<figure><img id='target' src='{reference}' alt='Selected'/><figcaption>Caption</figcaption></figure>"
                            + $"<p><img src='{reference}' alt='Shared'/></p>";
                var linked = xhtml + "<p><a href='#target'>See diagram</a></p></body></html>";
                session.UpdateDraft( buffer, linked );
                var target = linked.IndexOf( "Selected", StringComparison.Ordinal );
                var history = session.HistoryCount;
                var refused = false;
                try
                {
                    await session.RemoveImageAsync( buffer, target, target ).ConfigureAwait( false );
                }
                catch ( InvalidDataException error )
                {
                    refused = error.Message == ErrorText.Format( ErrorText.TheIDIsStillReferenced, "target", 1 );
                }
                Check( refused && buffer.Draft == linked && session.HistoryCount == history );
                session.UpdateDraft( buffer, xhtml + "</body></html>" );
                var result = await session.RemoveImageAsync( buffer, target, target ).ConfigureAwait( false );
                var document = XDocument.Parse( result.Text );
                Check( document.Descendants().Single( element => element.Name.LocalName == "img" ).Attribute( "alt" )?.Value == "Shared" );
                Check( document.Descendants().Single( element => element.Name.LocalName == "figcaption" ).Value == "Caption" );
                Check( session.Project.After!.Resources[ assetPath ].SequenceEqual( asset.Bytes ) );
            } ).ConfigureAwait( false );

        // Introduced by f3a1882a "Import image resources and edit accessible XHTML image properties" (no issue cited):
        // image payloads own their input, normalize file names and refuse unsupported formats and cancellation.
        await Test( "Image payloads own their input and normalize filenames while refusing unsupported formats and cancellation",
            async () =>
            {
                var bytes = Convert.FromBase64String( ImagePng );
                var asset = ImageAsset.Create( "C:\\outside\\..\\a # %.jpeg", bytes );
                var first = asset.Bytes[ 0 ];
                bytes[ 0 ] = 0;
                Check( asset.Bytes[ 0 ] == first && asset is { Name: "a.png", MediaType: "image/png" } );
                SourceRejected( () => ImageAsset.Create( "script.svg", Encoding.UTF8.GetBytes( "<svg/>" ) ) );
                var session = await SourceSession().ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var book = session.Project.After;
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync().ConfigureAwait( false );
                var canceled = false;
                try
                {
                    await session.ImportImageAsync( buffer, 0, 0, new( "", "Image" ), asset, cancellation.Token ).ConfigureAwait( false );
                }
                catch ( OperationCanceledException )
                {
                    canceled = true;
                }
                Check( canceled && ReferenceEquals( book, session.Project.After ) && session.HistoryCount == 0 && !buffer.Modified );
            } ).ConfigureAwait( false );
    }
}
