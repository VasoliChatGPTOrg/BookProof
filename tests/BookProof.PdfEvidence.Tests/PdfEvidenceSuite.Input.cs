using Vipl.BookProof.PdfEvidence.Localization;
using Vipl.BookProof.UI.Localization;

namespace Vipl.BookProof.PdfEvidence.Tests;

internal sealed partial class PdfEvidenceSuite
{
    private async Task InputChecks()
    {
        // #572, #657. Enforce the scan limit before native rendering, including a browser stream without a length.
        await Test( "Oversized PDF input stops at the first excess byte and leaves the caller's stream open",
            async () =>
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
            Check( file is { CanRead: true, Position: 0 } );
            await RefuseOversizedAsync( reader, blob );
            Check( blob is { CanRead: true, Position: limit + 1 } );
        } );

        // #657. Superseding a file picker must stop the previous read even when the source ignores cancellation.
        await Test( "A cancelled scan read does not consume the browser stream",
            async () =>
        {
            await using ForwardOnlyScan blob = new( [ 1, 2, 3 ] );
            PdfInputReader reader = new( new()
            {
                MaximumInputMiB = 1
            } );
            try
            {
                await reader.ReadAsync( blob, new CancellationToken( true ) );
                throw new CheckFailedException( "Cancelled scan accepted" );
            }
            catch ( OperationCanceledException )
            {
                Check( blob.Position == 0 );
            }
        } );
    }

    private static async Task RefuseOversizedAsync( PdfInputReader reader, Stream stream )
    {
        try
        {
            await reader.ReadAsync( stream, CancellationToken.None );
            throw new CheckFailedException( "Oversized scan accepted" );
        }
        catch ( InvalidDataException failure )
        {
            Check( failure.Message == ControlsText.Format( PdfEvidenceText.PDFExceedsTheMiBLimit, 1 ) );
        }
    }

    private sealed class ForwardOnlyScan( byte[] bytes ) : MemoryStream( bytes )
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();
    }
}
