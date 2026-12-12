namespace Vipl.BookProof.Findings;

/// <summary>
/// The category filter commands of the Validation ribbon: one stable command per rule family that the Problems panel can
/// list on its own, and one that lists every family. Each command sets the panel's category filter, which combines with
/// its severity filter.
/// </summary>
public static class ValidationCategoryCommands
{
    public const string All = "problem-category-all";

    /// <summary>The family each command lists in family order; null lists every family. The identifiers are stable command IDs.</summary>
    public static ImmutableArray<( string Id, ValidationRuleFamily? Family )> Commands { get; } = [
        ( All, null ),
        ( "problem-category-links-ids", ValidationRuleFamily.LinksAndIds ),
        ( "problem-category-css", ValidationRuleFamily.Css ),
        ( "problem-category-notes", ValidationRuleFamily.Notes ),
        ( "problem-category-pages", ValidationRuleFamily.Pages ),
        ( "problem-category-package", ValidationRuleFamily.Package ),
        ( "problem-category-markup", ValidationRuleFamily.Markup ),
        ( "problem-category-original-audit", ValidationRuleFamily.OriginalAudit )
    ];

    public static ImmutableArray<ValidationRuleFamily> Families { get; } =
        [ .. Commands.Where( command => command.Family.HasValue ).Select( command => command.Family!.Value ) ];

    public static IEnumerable<string> Ids => Commands.Select( command => command.Id );

    /// <summary>Whether <paramref name="id"/> is a category command, and the family it lists.</summary>
    public static bool TryFind( string id, out ValidationRuleFamily? family )
    {
        foreach ( var command in Commands.Where( command => command.Id == id ) )
        {
            family = command.Family;
            return true;
        }
        family = null;
        return false;
    }
}
