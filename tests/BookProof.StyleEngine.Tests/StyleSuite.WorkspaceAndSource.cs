using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vipl.BookProof.Core.Localization;
using Xunit;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.StyleEngine.Tests;

public sealed partial class StyleSuite
{
    // #667. Both history budgets use three consecutive committed edits with distinct revision markers.
    private static async Task<SourceBuffer> CommitThreeChanges( EditingSession session, string marker )
    {
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        for ( var round = 0; round < 3; round ++ )
        {
            session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", $"<p>{marker}{round}</p></body>" ) );
            await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        }
        return buffer;
    }

    [ Fact( DisplayName = "Committed snapshots share unchanged assets and retain independent bytes after caller mutation" ) ]
    public async Task CommittedSnapshot()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var asset = new byte[ 1024 * 1024 ];
        new Random( 47 ).NextBytes( asset );
        book.Resources[ "large.bin" ] = [ .. asset ];
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var buffer = await CommitThreeChanges( session, "asset" );

        var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
        style.Properties[ "color" ] = "#334455";
        await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        Assert.True( session.HistoryCount == 4 && session.HistoryBytes < 2L * asset.Length );
        asset[ 0 ] ^= 255;
        await UndoTwoEditsAsync( session, TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.Resources[ "large.bin" ][ 0 ] != asset[ 0 ] && !buffer.Draft.Contains( "asset2" ) );
    }
}
