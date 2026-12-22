using Avalonia.Layout;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// A field for a length of paper in the unit of the profile (#415, #416: "custom units"). It shows three decimals and keeps
/// the whole micrometers it was given until a person types another length.
/// </summary>
internal static class LengthField
{
    private const string ShownDecimals = "0.###";

    public static NumericUpDown Create( PaperUnit unit, long minimumMicrometers, long maximumMicrometers ) => new()
    {
        Minimum = PaperUnits.FromMicrometers( minimumMicrometers, unit ),
        Maximum = PaperUnits.FromMicrometers( maximumMicrometers, unit ),

        // A tenth of an inch or of a centimetre and a whole millimetre, point or pica: the same order of length.
        Increment = unit is PaperUnit.Inch or PaperUnit.Centimeter ? 0.1m : 1,
        FormatString = ShownDecimals,
        ShowButtonSpinner = false,
        MinWidth = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    extension( NumericUpDown field )
    {
        /// <summary>The length the field holds, or null while it is empty.</summary>
        public long? Length( PaperUnit unit ) => field.Value is { } typed ? PaperUnits.ToMicrometers( typed, unit ) : null;

        /// <summary>Shows a length unless the field already holds it, so that the text being typed is never rewritten.</summary>
        public void ShowLength( long micrometers, PaperUnit unit )
        {
            if ( field.Length( unit ) != micrometers )
            {
                field.Value = PaperUnits.FromMicrometers( micrometers, unit );
            }
        }
    }
}
