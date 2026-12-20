using Vipl.BookProof.PdfEvidence.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.PdfEvidence.Tests;

public sealed partial class PdfEvidenceSuite
{
    // #572, #657. Enforce the scan limit before native rendering, including a browser stream without a length.
    [ Fact( DisplayName = "Oversized PDF input stops at the first excess byte and leaves the caller's stream open" ) ]
    public async Task RefusesOversizedInput()
    {
        const int limit = 1024 * 1024;
        var bytes = new byte[ limit + 256 ];
        PdfInputReader reader = new( new()
        {
            MaximumInputMiB = 1
        } );
        using MemoryStream file = new( bytes );
        await using ForwardOnlyScan blob = new( bytes );
        await RefuseOversizedAsync( reader, file );
        Assert.True( file is { CanRead: true, Position: 0 } );
        await RefuseOversizedAsync( reader, blob );
        Assert.True( blob is { CanRead: true, Position: limit + 1 } );
    }

    // #657. Superseding a file picker must stop the previous read even when the source ignores cancellation.
    [ Fact( DisplayName = "A cancelled scan read does not consume the browser stream" ) ]
    public async Task CancelsStreamRead()
    {
        await using ForwardOnlyScan blob = new( [ 1, 2, 3 ] );
        PdfInputReader reader = new( new()
        {
            MaximumInputMiB = 1
        } );
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => reader.ReadAsync( blob, new CancellationToken( true ) ) );
        Assert.Equal( 0, blob.Position );
    }

    private static async Task RefuseOversizedAsync( PdfInputReader reader, Stream stream )
    {
        var failure = await Assert.ThrowsAsync<InvalidDataException>( () => reader.ReadAsync( stream, TestContext.Current.CancellationToken ) );
        Assert.Equal( ControlsText.Format( PdfEvidenceText.PDFExceedsTheMiBLimit, 1 ), failure.Message );
    }

    private sealed class ForwardOnlyScan( byte[] bytes ) : MemoryStream( bytes )
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();
    }
}
