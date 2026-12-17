using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{
    // Issue #159 (FIND-06): replacement preserves structure and produces clear errors; this protects the
    // tokenization it relies on, which keeps supplementary scalars and never normalizes isolated surrogate halves.
    [ Fact( DisplayName = "Projection tokenization retains supplementary scalars and never normalizes isolated surrogate halves" ) ]
    public async Task ProjectionTokens()
    {
        const string raw = "Čaj 😀 𐐀 e\u0301";
        var tokens = TextProjection.Tokenize( raw, new(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( tokens is [ _, { Value: "😀" }, { Value: "𐐀" }, { Key: "é" } ] );
        Assert.True( tokens.All( token => raw.Substring( token.Start, token.Length ) == token.Value ) && tokens[ 1 ].Length == 2 && tokens[ 2 ].Length == 2 );
        var malformed = TextProjection.Tokenize( "bad\uD83D", new(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( malformed.Last().Value == "\uD83D" && malformed.Last().Key == "\uD83D" );
        Assert.Single( Compare( await Html( "<p>Čaj 😀</p>" ), await Html( "<p>Čaj 😃</p>" ) ).Changes );
    }
}
