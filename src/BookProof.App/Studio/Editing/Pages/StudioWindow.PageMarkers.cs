namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditPageMarkerAsync() => RunContentDialogAsync( "insert-page",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var target = await DescribeContentAsync( input, work, SourcePageMarkers.Describe );
        if ( !Current() )
            return;
        var choice = await Dialogs.PageMarkerAsync( this, target, SourcePageMarkers.Allows( context.Profile, target ) );
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.PageMarkerEditContextChanged;
            return;
        }
        var result = await Session.EditPageMarkerAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, choice, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.PageMarkerUpdated );

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private void RegisterPageMarkerCommands()
    {
        _commandRouter.Register( "insert-page", EditPageMarkerAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( ThematicBreakCommand, InsertThematicBreakAsync, () => ContentEditingUnavailable() );
    }

    private const string ThematicBreakCommand = "insert-thematic-break";

    /// <summary>Inserts a thematic break at the caret as one undoable draft edit, splitting a paragraph when the caret is inside it.</summary>
    private async Task InsertThematicBreakAsync()
    {
        if ( CommandRefused( ThematicBreakCommand ) )
            return;
        await TransformContentAsync( SourceBreaks.InsertThematicBreak, UiText.ThematicBreakInserted );
    }
}
