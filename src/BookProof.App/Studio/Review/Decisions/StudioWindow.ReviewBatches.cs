namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ImmutableArray<string> _decisionCommands = [];

    private ReviewSession? Decisions => SessionParticipants?.Find<ReviewSession>();

    private void RegisterDecisionCommands()
    {
        ReviewCommands commands = new( () => Decisions, ReviewActions.CurrentReviewQueue, UiText.Lookup );
        _decisionCommands = commands.Register( _commandRouter, ReviewActions.ApplyAsync, ReviewActions.AcceptBatchAsync );
        _correction.After.TextChanged += ( _, _ ) => UpdateCommandAvailability( _decisionCommands );
        _navigation.Changes.Results.SelectionChanged += ( _, _ ) => UpdateCommandAvailability( _decisionCommands );
    }
}
