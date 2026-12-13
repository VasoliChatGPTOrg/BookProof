using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Findings;

/// <summary>Each filter changes one dimension of the current list without resetting the other or its search text.</summary>
public interface IProblemFilterTarget
{
    FindingLevel? Filter { get; set; }

    void SetCategory( ValidationRuleFamily? family );

    bool IsCategorySelected( ValidationRuleFamily? family );
}

/// <summary>The same exact commands drive the palette, ribbon and the Problems list.</summary>
public static class ProblemFilterCommands
{
    public static ImmutableArray<( string Id, FindingLevel? Level, string TitleKey, string Icon )> Severities { get; } = [
        ( "problem-filter-all", null, "ListProblemsOfEverySeverity", "filter" ),
        ( "problem-filter-errors", FindingLevel.Error, "ListOnlyValidationErrors", "error" ),
        ( "problem-filter-warnings", FindingLevel.Warning, "ListOnlyValidationWarnings", "warning" ),
        ( "problem-filter-suggestions", FindingLevel.Suggestion, "ListOnlyValidationSuggestions", "info" )
    ];

    private static readonly ImmutableDictionary<string, FindingLevel?> Levels =
        Severities.ToImmutableDictionary( command => command.Id, command => command.Level, StringComparer.Ordinal );

    public static ImmutableArray<string> Register<T>( CommandRegistry<T> router, IProblemFilterTarget target, Func<string?> revisionUnavailable )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        foreach ( var command in Severities )
        {
            router.Register( command.Id, () => target.Filter = command.Level, revisionUnavailable );
        }
        foreach ( var command in ValidationCategoryCommands.Commands )
        {
            router.Register( command.Id, () => target.SetCategory( command.Family ), revisionUnavailable );
        }
    } );

    /// <summary>Null leaves unrelated commands to their owners. Accessibility alone is distinct from all categories.</summary>
    public static bool? IsSelected( string id, IProblemFilterTarget target )
    {
        if ( Levels.TryGetValue( id, out var level ) )
            return target.Filter == level;
        return ValidationCategoryCommands.TryFind( id, out var family ) ? target.IsCategorySelected( family ) : null;
    }
}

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
