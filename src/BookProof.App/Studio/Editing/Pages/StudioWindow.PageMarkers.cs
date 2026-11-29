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
        _commandRouter.Register( AnchorCommand, InsertAnchorAsync, () => ContentEditingUnavailable() );
    }

    private const string AnchorCommand = "insert-anchor";
    private const string AnchorIdPrefix = "anchor-";

    /// <summary>
    /// Asks for an ID that the active resource does not use and inserts an empty target with it at the caret, after
    /// checking that the source and caret are still the ones the dialog was opened for.
    /// </summary>
    private Task InsertAnchorAsync() => RunContentDialogAsync( AnchorCommand,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var used = SourceAnchors.UsedIds( input.Source.Text, work.Token );
        var suggested = Enumerable.Range( 1, used.Count + 1 ).Select( number => AnchorIdPrefix + number ).First( id => !used.Contains( id ) );
        var id = await Dialogs.AnchorAsync( this, input.Source.Buffer.Path, used, suggested );
        if ( string.IsNullOrWhiteSpace( id ) )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = UiText.AnchorTargetChanged;
            return;
        }

        await TransformContentAsync( input, ( source, anchor, active, ct ) => SourceAnchors.Insert( source, anchor, active, id, ct ), UiText.Format( UiText.AnchorInserted, id ) );
    } );

    private const string ThematicBreakCommand = "insert-thematic-break";

    /// <summary>Inserts a thematic break at the caret as one undoable draft edit, splitting a paragraph when the caret is inside it.</summary>
    private async Task InsertThematicBreakAsync()
    {
        if ( CommandRefused( ThematicBreakCommand ) )
            return;
        await TransformContentAsync( SourceBreaks.InsertThematicBreak, UiText.ThematicBreakInserted );
    }
}
