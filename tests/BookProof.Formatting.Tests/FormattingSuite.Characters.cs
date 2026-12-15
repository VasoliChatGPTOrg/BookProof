namespace Vipl.BookProof.Formatting.Tests;

internal sealed partial class FormattingSuite
{
    private async Task CharacterStepsAsync()
    {
        // #370 (e52ca3fb), moved from GuiSuite.HomeTypography in #667 and from CoreSuite.CharacterFormatting in #677:
        // the size ladder of the font commands belongs to Formatting.
        await Test( "Font size steps follow each unit's ladder, stay inside their limits and fall back to a relative size",
            () =>
            {
                ( string? Current, bool Larger, string Expected )[] cases =
                [
                    ( "12pt", true, "14pt" ),
                    ( "12pt", false, "11pt" ),
                    ( "10.5pt", true, "11pt" ),
                    ( "72pt", true, "72pt" ),
                    ( "6pt", false, "6pt" ),
                    ( "16px", true, "18px" ),
                    ( "16px", false, "14px" ),
                    ( "15px", true, "16px" ),
                    ( "1em", true, "1.1em" ),
                    ( "1.25rem", false, "1.15rem" ),
                    ( "4em", true, "4em" ),
                    ( "0.5em", false, "0.5em" ),
                    ( "100%", true, "110%" ),
                    ( "50%", false, "50%" ),
                    ( null, true, "1.1em" ),
                    ( "inherit", false, "0.9em" ),
                    ( "medium", true, "1.1em" ),
                    // #370 also requires stable limits and a relative step when the size is not positive and finite.
                    ( " 16PX ", true, "18px" ),
                    ( "8px", false, "8px" ),
                    ( "96px", true, "96px" ),
                    ( "400%", true, "400%" ),
                    ( "375%", true, "385%" ),
                    ( "0pt", false, "0.9em" ),
                    ( "-1px", true, "1.1em" ),
                    ( "NaNrem", true, "1.1em" ),
                    ( "1e999em", false, "0.9em" )
                ];
                foreach ( var ( current, larger, expected ) in cases )
                {
                    var stepped = FontSizeSteps.Step( current, larger );
                    Check( stepped == expected, $"{current ?? "no size"} {( larger ? "larger" : "smaller" )} gave {stepped}, expected {expected}" );
                }
                return Task.CompletedTask;
            } );
    }
}
