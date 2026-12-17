using Vipl.BookProof.Core;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

public sealed partial class FindingsSuite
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

    private static CommandRegistry<FilterDeclaration> NavigationRouter() => new( () => null, () => [ .. ProblemNavigationCommands.Definitions.Select( command => new FilterDeclaration( command.Id ) ) ] );

    private static CommandRegistry<FilterDeclaration> RunRouter() => new( () => null, () => [ .. ValidationRunCommands.Definitions.Select( command => new FilterDeclaration( command.Id ) ) ] );
    // #646 and #470 (914ca121). Keep both placements on one live cancellation rule,
    // and never use the built-in validator to claim a successful EPUBCheck.
    [ Fact( DisplayName = "Validation run controls reject an absent EPUBCheck and cancel only an active check" ) ]
    public async Task ValidationRunControls()
    {
        Assert.True( ValidationRunCommands.Definitions is [ ( "validation-epubcheck", "RunEpubCheck", "reviewed" ), ( "validation-cancel", "CancelRunningValidation", "close" ) ] );
        var router = RunRouter();
        var running = false;
        var cancelled = 0;
        var language = "first";
        var ids = ValidationRunCommands.Register( router, () => running, Cancel, key => $"{language} {key}" );
        Assert.True( ids.SequenceEqual( [ "validation-epubcheck", "validation-cancel" ] ) );
        Assert.True( !router.HasHandler( "validation-cancel-all" ) && !router.HasHandler( "validation-epubcheck-extra" ) );
        Assert.True( await router.ExecuteAsync( ids[ 0 ] ) == "first EpubCheckUnavailable" );
        Assert.True( await router.ExecuteAsync( ids[ 1 ] ) == "first NoValidationRunning" && cancelled == 0 );
        language = "second";
        running = true;
        Assert.True( router.Unavailable( ids[ 0 ] ) == "second EpubCheckUnavailable" && router.Unavailable( ids[ 1 ] ) is null );
        Assert.True( await router.ExecuteAsync( ids[ 1 ] ) is null && cancelled == 1 );
        Assert.True( await router.ExecuteAsync( ids[ 1 ] ) == "second NoValidationRunning" && cancelled == 1 );
        return;
        void Cancel()
        {
            running = false;
            cancelled ++;
        }
    }

    // #646 and #470. A supplied provider owns the asynchronous result and only its own workspace.
    [ Fact( DisplayName = "EPUBCheck waits for the bound provider without affecting an independent workspace" ) ]
    public async Task SuppliedEpubCheck()
    {
        var available = RunRouter();
        var absent = RunRouter();
        var finished = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        var calls = 0;
        ValidationRunCommands.Register( absent, () => false, () => calls --, key => key );
        // #470 and #646. Cancellation is routed while the backend still owns the pending command.
        var cancelled = 0;
        ValidationRunCommands.Register( available, () => !finished.Task.IsCompleted, () => cancelled ++, key => key, RunAsync );
        var checking = available.ExecuteAsync( ValidationRunCommands.EpubCheck );
        Assert.True( calls == 1 && !checking.IsCompleted && available.CurrentId == ValidationRunCommands.EpubCheck );
        Assert.True( await absent.ExecuteAsync( ValidationRunCommands.EpubCheck ) == "EpubCheckUnavailable" );
        Assert.True( await available.ExecuteAsync( ValidationRunCommands.CancelValidation ) is null && cancelled == 1 );
        Assert.True( available.CurrentId == ValidationRunCommands.EpubCheck && ReferenceEquals( available.LastExecution, checking ) );
        finished.SetResult();
        Assert.True( await checking is null && calls == 1 && !available.IsExecuting );
        return;
        Task RunAsync()
        {
            calls ++;
            return finished.Task;
        }
    }

    // #646 and #632 (3b1c0de4). An existing cancel binding must roll back the provider command too.
    [ Fact( DisplayName = "A validation command collision preserves the prior handler and removes the partial group" ) ]
    public async Task ValidationRunCollision()
    {
        var router = RunRouter();
        var original = 0;
        router.Register( ValidationRunCommands.CancelValidation, () => original ++ );
        Assert.True( Throws<InvalidOperationException>( () => ValidationRunCommands.Register( router, () => true, () => original --, key => key ) ) );
        Assert.True( !router.HasHandler( ValidationRunCommands.EpubCheck ) );
        Assert.True( await router.ExecuteAsync( ValidationRunCommands.CancelValidation ) is null && original == 1 );
    }

    // #646 and #470 (ad637116, 2de9b417). A newer publication cannot authorize the previous run's rows.
    [ Fact( DisplayName = "Previous and Next follow the displayed check and refuse replaced runs before selection changes" ) ]
    public async Task NavigationCommands()
    {
        Assert.True( ProblemNavigationCommands.Definitions is [ ( "problem-previous", "PreviousValidationProblem", "previous" ), ( "problem-next", "NextValidationProblem", "next" ) ] );
        var registry = new FindingsRegistry();
        var session = await RegistrySession();
        var input = FindingsInput.Of( session );
        var validation = Validated( registry.Begin( FindingSource.Validation, input ), "same" );
        var ( _, audit ) = ImageAudit( registry, input );
        Assert.True( registry.Publish( validation ) && registry.Publish( audit ) );
        ProblemFindings results = new( validation, audit );
        ProblemList rows = new( results, null, null, false, null );
        var router = NavigationRouter();
        List<int> steps = [];
        ProblemNavigationCommands commands = new( () => rows, snapshot => registry.IsCurrent( session, snapshot ), key => "localized " + key );
        var ids = commands.Register( router, direction =>
        {
            steps.Add( direction );
            return Task.CompletedTask;
        } );
        Assert.True( ids.SequenceEqual( [ "problem-previous", "problem-next" ] ) && !router.HasHandler( "problem-next-extra" ) );
        Assert.True( await router.ExecuteAsync( ids[ 0 ] ) is null );
        Assert.True( registry.Publish( Validated( registry.Begin( FindingSource.Validation, input ), "same" ) ) );
        Assert.True( await router.ExecuteAsync( ids[ 1 ] ) == "localized ValidationProblemIsStaleRunValidationAndSelectThe" );
        rows = new( results, null, null, false, finding => finding.Source == FindingSource.Accessibility );
        Assert.True( await router.ExecuteAsync( ids[ 1 ] ) == "localized NoValidationProblemsListed" );
        rows = new( results, null, null, true, null );
        Assert.True( await router.ExecuteAsync( ids[ 1 ] ) is null );
        Assert.True( registry.Publish( ImageAudit( registry, input ).Snapshot ) );
        Assert.True( await router.ExecuteAsync( ids[ 0 ] ) == "localized AccessibilityFindingsStale" );
        rows = new( results, null, null, true, _ => false );
        Assert.True( await router.ExecuteAsync( ids[ 0 ] ) == "localized NoAccessibilityProblemsListed" );
        Assert.True( steps.SequenceEqual( [ - 1, 1 ] ) );
    }

    // #646 and #632 (3b1c0de4). Neither direction may leak into another registration on collision.
    [ Fact( DisplayName = "A duplicate Next handler preserves the original binding and rolls back Previous" ) ]
    public async Task NavigationCollision()
    {
        var router = NavigationRouter();
        var calls = 0;
        router.Register( ProblemNavigationCommands.Next, () => calls ++ );
        ProblemNavigationCommands commands = new( () => new( new( null, null ), null, null, false, null ), _ => false, key => key );
        try
        {
            commands.Register( router, _ => Task.CompletedTask );
            Assert.Fail( "An existing Next handler must prevent the group from being registered" );
        }
        catch ( InvalidOperationException )
        {
            Assert.True( !router.HasHandler( ProblemNavigationCommands.Previous ) );
        }

        Assert.True( await router.ExecuteAsync( ProblemNavigationCommands.Next ) is null && calls == 1 );
    }

    // #646 and #470 (e271000b, 0615b97b). Both menus act on the same list, even after another revision is opened.
    [ Fact( DisplayName = "Every severity and category dispatches by exact ID and respects the active revision" ) ]
    public async Task DispatchesFilters()
    {
        Assert.True( ProblemFilterCommands.Severities is [ ( "problem-filter-all", null, "ListProblemsOfEverySeverity", "filter" ), ( "problem-filter-errors", FindingLevel.Error, "ListOnlyValidationErrors", "error" ), ( "problem-filter-warnings", FindingLevel.Warning, "ListOnlyValidationWarnings", "warning" ), ( "problem-filter-suggestions", FindingLevel.Suggestion, "ListOnlyValidationSuggestions", "info" ) ] );
        var router = FilterRouter();
        FilterTarget target = new()
        {
            AccessibilityOnly = true
        };
        var reason = "no revision";
        var registered = ProblemFilterCommands.Register( router, target, () => reason );
        Assert.True( registered.SequenceEqual( FilterIds ) );
        foreach ( var id in registered )
        {
            Assert.True( await router.ExecuteAsync( id ) == reason );
            Assert.True( target is { AccessibilityOnly: true, Filter: null } );
        }

        Assert.True( ProblemFilterCommands.IsSelected( ValidationCategoryCommands.All, target ) == false );
        Assert.True( ProblemFilterCommands.IsSelected( "problem-filter-errors-extra", target ) is null );
        Assert.True( !router.HasHandler( "problem-filter-errors-extra" ) && !router.HasHandler( "problem-category-" ) );
        reason = null;
        foreach ( var ( severityId, level, _, _ ) in ProblemFilterCommands.Severities )
        {
            var category = target.Category;
            Assert.True( await router.ExecuteAsync( severityId ) is null );
            Assert.True( target.Filter == level && target.Category == category );
            foreach ( var ( categoryId, family ) in ValidationCategoryCommands.Commands )
            {
                Assert.True( await router.ExecuteAsync( categoryId ) is null );
                Assert.True( target.IsCategorySelected( family ) && target.Filter == level );
                var selected = registered.Where( id => ProblemFilterCommands.IsSelected( id, target ) == true );
                Assert.True( selected.SequenceEqual( [ severityId, categoryId ] ) );
            }
        }

        reason = "revision closed";
        Assert.True( await router.ExecuteAsync( ValidationCategoryCommands.All ) == reason && target.Category == ValidationRuleFamily.OriginalAudit );
    }

    // #646 and #632 (3b1c0de4). A collision in the final family must roll back both sets of commands.
    [ Fact( DisplayName = "A duplicate category leaves no partial severity or family bindings" ) ]
    public void RejectsDuplicateBindings()
    {
        var router = FilterRouter();
        var duplicate = ValidationCategoryCommands.Ids.Last();
        FilterTarget target = new();
        router.Register( duplicate, () => target.AccessibilityOnly = true );
        try
        {
            ProblemFilterCommands.Register( router, target, () => null );
            Assert.Fail( "The last category was registered twice" );
        }
        catch ( InvalidOperationException )
        {
            Assert.True( FilterIds.Where( router.HasHandler ).SequenceEqual( [ duplicate ] ) );
        }
    }
}
