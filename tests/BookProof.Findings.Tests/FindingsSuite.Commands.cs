using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Findings.Tests;

internal sealed partial class FindingsSuite
{
    private sealed record FilterDeclaration( string Id ) : ICommandDeclaration
    {
        public string? MissingHandlerReason => null;

        public ContentCommandScope? RequiredContentScope => null;
    }

    private sealed class FilterTarget : IProblemFilterTarget
    {
        public FindingLevel? Filter { get; set; }
        internal bool AccessibilityOnly { get; set; }
        internal ValidationRuleFamily? Category { get; private set; }

        public void SetCategory( ValidationRuleFamily? family )
        {
            AccessibilityOnly = false;
            Category = family;
        }

        public bool IsCategorySelected( ValidationRuleFamily? family ) => !AccessibilityOnly && Category == family;
    }

    private static IEnumerable<string> FilterIds => ProblemFilterCommands.Severities.Select( item => item.Id ).Concat( ValidationCategoryCommands.Ids );

    private static CommandRegistry<FilterDeclaration> FilterRouter() => new( () => null, () => [ .. FilterIds.Select( id => new FilterDeclaration( id ) ) ] );

    private async Task FilterCommandChecks()
    {
        // #646 and #470 (e271000b, 0615b97b). Both menus act on the same list, even after another revision is opened.
        await Test( "Every severity and category dispatches by exact ID and respects the active revision",
            async () =>
        {
            Check( ProblemFilterCommands.Severities is [
                ( "problem-filter-all", null, "ListProblemsOfEverySeverity", "filter" ),
                ( "problem-filter-errors", FindingLevel.Error, "ListOnlyValidationErrors", "error" ),
                ( "problem-filter-warnings", FindingLevel.Warning, "ListOnlyValidationWarnings", "warning" ),
                ( "problem-filter-suggestions", FindingLevel.Suggestion, "ListOnlyValidationSuggestions", "info" )
            ] );

            var router = FilterRouter();
            FilterTarget target = new()
            {
                AccessibilityOnly = true
            };
            var reason = "no revision";
            var registered = ProblemFilterCommands.Register( router, target, () => reason );
            Check( registered.SequenceEqual( FilterIds ) );
            foreach ( var id in registered )
            {
                Check( await router.ExecuteAsync( id ) == reason );
                Check( target is { AccessibilityOnly: true, Filter: null } );
            }
            Check( ProblemFilterCommands.IsSelected( ValidationCategoryCommands.All, target ) == false );
            Check( ProblemFilterCommands.IsSelected( "problem-filter-errors-extra", target ) is null );
            Check( !router.HasHandler( "problem-filter-errors-extra" ) && !router.HasHandler( "problem-category-" ) );

            reason = null;
            foreach ( var ( severityId, level, _, _ ) in ProblemFilterCommands.Severities )
            {
                var category = target.Category;
                Check( await router.ExecuteAsync( severityId ) is null );
                Check( target.Filter == level && target.Category == category );
                foreach ( var ( categoryId, family ) in ValidationCategoryCommands.Commands )
                {
                    Check( await router.ExecuteAsync( categoryId ) is null );
                    Check( target.IsCategorySelected( family ) && target.Filter == level );
                    var selected = registered.Where( id => ProblemFilterCommands.IsSelected( id, target ) == true );
                    Check( selected.SequenceEqual( [ severityId, categoryId ] ) );
                }
            }

            reason = "revision closed";
            Check( await router.ExecuteAsync( ValidationCategoryCommands.All ) == reason && target.Category == ValidationRuleFamily.OriginalAudit );
        } );

        // #646 and #632 (3b1c0de4). A collision in the final family must roll back both sets of commands.
        await Test( "A duplicate category leaves no partial severity or family bindings",
            () =>
        {
            var router = FilterRouter();
            var duplicate = ValidationCategoryCommands.Ids.Last();
            FilterTarget target = new();
            router.Register( duplicate, () => target.AccessibilityOnly = true );
            try
            {
                ProblemFilterCommands.Register( router, target, () => null );
                Check( false, "The last category was registered twice" );
            }
            catch ( InvalidOperationException )
            {
                Check( FilterIds.Where( router.HasHandler ).SequenceEqual( [ duplicate ] ) );
            }
            return Task.CompletedTask;
        } );
    }
}
