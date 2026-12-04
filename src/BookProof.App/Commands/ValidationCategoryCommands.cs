namespace Vipl.BookProof.App.Commands;

/// <summary>
/// The category filter commands of the Validation ribbon: one stable command per rule family that the Problems panel can
/// list on its own, and one that lists every family. Each command sets the panel's category filter, which combines with
/// its severity filter.
/// </summary>
internal static class ValidationCategoryCommands
{
    internal const string All = "problem-category-all";

    /// <summary>The family each command lists in family order; null lists every family. The identifiers are stable command IDs.</summary>
    internal static ImmutableArray<( string Id, ValidationRuleFamily? Family )> Commands { get; } = [
        ( All, null ),
        ( "problem-category-links-ids", ValidationRuleFamily.LinksAndIds ),
        ( "problem-category-css", ValidationRuleFamily.Css ),
        ( "problem-category-notes", ValidationRuleFamily.Notes ),
        ( "problem-category-pages", ValidationRuleFamily.Pages ),
        ( "problem-category-package", ValidationRuleFamily.Package ),
        ( "problem-category-markup", ValidationRuleFamily.Markup ),
        ( "problem-category-original-audit", ValidationRuleFamily.OriginalAudit )
    ];

    internal static IEnumerable<string> Ids => Commands.Select( command => command.Id );

    /// <summary>Whether <paramref name="id"/> is a category command, and the family it lists.</summary>
    internal static bool TryFind( string id, out ValidationRuleFamily? family )
    {
        foreach ( var command in Commands )
        {
            if ( command.Id == id )
            {
                family = command.Family;
                return true;
            }
        }
        family = null;
        return false;
    }

    /// <summary>The menu choices in family order, each named by its category.</summary>
    internal static ( string Label, string Id )[] Choices() =>
        [ .. Commands.Select( command => ( command.Family is { } family ? UiText.Caption( family ) : UiText.AllCategories, command.Id ) ) ];

    internal static IEnumerable<CommandDefinition> Definitions() => Commands.Select( command => new CommandDefinition( command.Id,
        command.Family is { } family ? UiText.Format( UiText.ListOnlyValidationCategory, family ) : UiText.ListProblemsOfEveryCategory,
        UiText.Validation,
        Icon: "filter" ) );
}
