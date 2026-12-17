using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>Issue #419 (imposition, booklet, signatures and duplex): the blanks and signature remainders a plan reports.</summary>
public sealed partial class PrintModelSuite
{
    private static PrintImpositionSettings Imposition( PrintImpositionKind kind, int signaturePages ) =>
        new( kind, signaturePages, PrintSheetDuplex.LongEdge, 297_000, 210_000, 0, 0, 0, false );

    // #419: "blank padding"; "Validate even/odd page counts, signature remainders"; "page permutation (no omissions/duplicates
    // except intentional blanks)". The plan states how many positions are intentional blanks and how many pages the short
    // last signature holds, so a preview or preflight can report them instead of hiding them.
    [ Theory( DisplayName = "An imposition plan counts its intentional blanks and the pages of a short last signature" ) ]
    [ InlineData( PrintImpositionKind.Booklet, 0, 10, 2, null ) ]
    [ InlineData( PrintImpositionKind.Booklet, 0, 12, 0, null ) ]
    [ InlineData( PrintImpositionKind.Signatures, 16, 40, 0, 8 ) ]
    [ InlineData( PrintImpositionKind.Signatures, 16, 38, 2, 6 ) ]
    [ InlineData( PrintImpositionKind.Signatures, 16, 32, 0, null ) ]
    [ InlineData( PrintImpositionKind.TwoUp, 0, 5, 3, null ) ]
    [ InlineData( PrintImpositionKind.Sequential, 0, 3, 1, null ) ]
    public void CountsBlanksAndRemainders( PrintImpositionKind kind, int signaturePages, int pageCount, int blanks, int? remainder )
    {
        var plan = PrintImpositionPlan.Create( pageCount, 148_000, 210_000, Imposition( kind, signaturePages ) );
        Assert.Equal( blanks, plan.BlankPages );
        Assert.Equal( remainder, plan.SignatureRemainder( pageCount ) );

        // Every page stands exactly once, so the blanks are all the plan adds.
        var placed = plan.Sides.SelectMany( side => side.Pages ).OfType<int>().Order().ToArray();
        Assert.Equal( Enumerable.Range( 0, pageCount ), placed );
    }
}
