using Vipl.BookProof.Typography.Localization;

namespace Vipl.BookProof.Typography;

public static class SourceCharacters
{
    public const char NonbreakingSpace = '\u00A0';
    public const char SoftHyphen = '\u00AD';

    public static SourceStructureResult Insert( string source, int anchor, int active, AuthorCharacter character, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        SourceTextRuns.CheckBoundary( source, anchor );
        SourceStructure.PhrasingParent( elements, anchor, active, TypographyErrors.PlaceCaretForAuthorCharacter );
        if ( elements.Any( element => element.IsSemanticReference && element.OpenEnd <= anchor && element.CloseStart >= anchor ) )
        {
            throw new InvalidDataException( TypographyErrors.PlaceCaretForAuthorCharacter );
        }
        var text = character switch
        {
            AuthorCharacter.NonbreakingSpace => NonbreakingSpace.ToString(),
            AuthorCharacter.SoftHyphen => SoftHyphen.ToString(),
            _ => throw new InvalidDataException( TypographyErrors.UnsupportedAuthorCharacter )
        };
        var updated = SourceText.ApplyEdits( source, [ ( anchor, 0, text ) ], ct );
        return new( updated, anchor + text.Length, anchor + text.Length );
    }
}
