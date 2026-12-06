namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditPageMarkerAsync() => EditPageMarkerAsync( "insert-page", null );

    /// <summary>
    /// Proposes the label after the preceding printed page marker in reading order for a new marker at the caret; a label
    /// that is neither Arabic nor Roman proposes nothing, so the user enters it.
    /// </summary>
    private Task InsertNextPageMarkerAsync()
    {
        if ( Session.Project.After is not { } book || ActiveBuffer is not { } buffer )
            return EditPageMarkerAsync( PageAutoIncrementCommand, null );
        var path = buffer.Path;
        string[] preceding = [ .. book.Documents.TakeWhile( document => document.Path != path ).Select( document => LiveRevisionSource( book, document.Path ) ) ];
        return EditPageMarkerAsync( PageAutoIncrementCommand,
            ( input, target ) => target.Existing ? target
            : target with
            {
                Label = PageLabels.Suggest( preceding, input.Source.Text, Math.Max( input.Range.Anchor, input.Range.Active ) ).Next ?? ""
            } );
    }

    private const string PageAutoIncrementCommand = "page-auto-increment";
    private const string PageFromPdfCommand = "page-from-pdf";

    private string? PageFromPdfUnavailable() => ContentEditingUnavailable() ?? ( Session.Project.PdfContent.IsDefault ? UiText.PageFromPdfRequiresScan : null );

    /// <summary>
    /// Proposes the printed label that the calibration assigns to the current physical PDF page and inserts it only after
    /// the user approves it in the marker editor. A page with no label or with several refuses instead of inventing one.
    /// </summary>
    private async Task InsertPdfPageMarkerAsync()
    {
        var physical = Session.Project.PdfPage;
        var map = await GetNavigationMapAsync( CancellationToken.None ).ConfigureAwait(false);
        var page = map.PrintedPagesOn( physical, Session.Project.PageMapping ) switch
        {
            [ var only ] => only,
            [] => throw new BookOperationRefusedException( UiText.Format( UiText.PdfPageHasNoPrintedLabel, physical ) ),
            _ => throw new BookOperationRefusedException( UiText.Format( UiText.PdfPageLabelAmbiguous, physical ) )
        };
        await EditPageMarkerAsync( PageFromPdfCommand, ( _, target ) => target.Existing ? target : target with
        {
            Label = page.Label
        } ).ConfigureAwait(false);
    }

    private Task EditPageMarkerAsync( string command, Func<ContentSelection, SourcePageMarkerTarget, SourcePageMarkerTarget>? propose ) => RunContentDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var described = await DescribeContentAsync( input, work, SourcePageMarkers.Describe ).ConfigureAwait(false);
        var target = propose?.Invoke( input, described ) ?? described;
        if ( !Current() )
            return;
        var choice = await Dialogs.PageMarkerAsync( this, target, SourcePageMarkers.Allows( context.Profile, target ) ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.PageMarkerEditContextChanged;
            return;
        }
        var result = await Session.EditPageMarkerAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, choice, work.Token ).ConfigureAwait(false);
        await ShowContentTransactionAsync( input, result, UiText.PageMarkerUpdated ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private void RegisterPageMarkerCommands()
    {
        _commandRouter.Register( "insert-page", EditPageMarkerAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( PageAutoIncrementCommand, InsertNextPageMarkerAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( PageFromPdfCommand, InsertPdfPageMarkerAsync, PageFromPdfUnavailable );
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
        var id = await Dialogs.AnchorAsync( this, input.Source.Buffer.Path, used, suggested ).ConfigureAwait(false);
        if ( string.IsNullOrWhiteSpace( id ) )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = UiText.AnchorTargetChanged;
            return;
        }

        await TransformContentAsync( input, ( source, anchor, active, ct ) => SourceAnchors.Insert( source, anchor, active, id, ct ), UiText.Format( UiText.AnchorInserted, id ) ).ConfigureAwait(false);
    } );

    private const string ThematicBreakCommand = "insert-thematic-break";

    /// <summary>Inserts a thematic break at the caret as one undoable draft edit, splitting a paragraph when the caret is inside it.</summary>
    private async Task InsertThematicBreakAsync()
    {
        if ( CommandRefused( ThematicBreakCommand ) )
            return;
        await TransformContentAsync( SourceBreaks.InsertThematicBreak, UiText.ThematicBreakInserted ).ConfigureAwait(false);
    }
}
