using Vipl.BookProof.Validation.Localization;
using static Vipl.BookProof.SourceModel.SourceInlineFormatting;

namespace Vipl.BookProof.Validation;

public static class ProfileFormatting
{
    public static SourceStructureResult Paint( string source, int anchor, int active, InlineFormat formats, ValidationProfile profile, CancellationToken ct = default )
    {
        profile.ValidateConfiguration();
        if ( ( formats & ~ InlineFormats.All ) != InlineFormat.None )
        {
            throw new InvalidDataException( ValidationErrors.UnknownInlineFormatting );
        }
        var marks = InlineFormats.Individual.Where( format => formats.HasFlag( format ) ).ToArray();
        return marks.Any( format => !profile.AllowedElements.Contains( InlineFormats.TagFor( format ) ) )
            ? throw new InvalidDataException( ValidationErrors.ProfileDisallowsInlineFormatting )
            : marks.Aggregate( Clear( source, anchor, active, ct ), ( result, format ) => Toggle( result.Text, result.Anchor, result.Active, format, ct ) );
    }
}
