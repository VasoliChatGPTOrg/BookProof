using Avalonia.Input;
using Avalonia.Interactivity;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by CancelSourceWork.
    private readonly LatestOperation _sourceWork = new();

    internal Task SourceNavigationTask { get; private set; } = Task.CompletedTask;

    private void CancelSourceWork() => _sourceWork.Cancel();

    private async Task NavigateSourceAsync( SourceAction action )
    {
        var context = Selections.CaptureCode();
        using var operation = _sourceWork.Begin();
        try
        {
            if ( action == SourceAction.GoToLine )
            {
                await GoToSourceLineAsync( context, operation.Token );
                return;
            }
            var resource = context.Book.GetResource( context.Buffer.Path );
            var css = SourceEditingSession.GrammarFor( resource ) == SourceGrammar.Css;
            if ( action is SourceAction.MatchTag or SourceAction.MatchBracket )
            {
                GlobalStatus.Text = UiText.FindingThePairedSourceTagOrBracket;
                await MatchSourcePairAsync( context, css, operation.Token );
                return;
            }
            GlobalStatus.Text = UiText.ResolvingALocalSourceReference;
            await FollowSourceReferenceAsync( context, resource, css, operation.Token );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = OperationFailure( ex, UiText.Source, UiText.SourceNavigationUnavailableMessage );
            if ( !_closed && operation.IsCurrent && failure is not null )
            {
                GlobalStatus.Text = failure;
            }
        }
    }

    /// <summary>Moves the caret to a chosen line and column when the source and caret did not change while the dialog was open.</summary>
    private async Task GoToSourceLineAsync( SourceContext context, CancellationToken token )
    {
        var current = new SourceLineChoice( context.Editor.TextArea.Caret.Line, context.Editor.TextArea.Caret.Column );
        var lengths = context.Editor.Document.Lines.Select( line => line.Length ).ToArray();
        var choice = await Dialogs.SourceLineAsync( this, context.Buffer.Path, lengths, current );
        if ( choice is null || token.IsCancellationRequested )
            return;
        if ( !Selections.IsCurrentCode( context ) )
        {
            GlobalStatus.Text = UiText.SourceOrCaretChangedRetryGoToLineFrom;
            return;
        }
        var target = SourceNavigation.AtLine( context.Text, choice.Line, choice.Column );
        SelectSourceRange( context.Editor, context.Buffer, new( target.Offset, 0 ) );
        GlobalStatus.Text = UiText.Format( UiText.Source2, context.Buffer.Side, context.Buffer.Path, target.Line, target.Column );
    }

    /// <summary>Selects the paired XML tag or CSS delimiter at the caret, found on a worker.</summary>
    private async Task MatchSourcePairAsync( SourceContext context, bool css, CancellationToken token )
    {
        var caret = context.Length > 0 ? context.Start : context.Caret;
        var target = await Task.Run( () =>
            {
                if ( !css )
                    return SourceCaretNavigation.MatchingTag( context.Text, caret, token );
                var layout = SourceLayout.Analyze( context.Text, true, token );
                return new SourceTagTarget( layout.MatchAt( caret ) ?? throw new InvalidDataException( layout.Truncated ? UiText.CSSBracketIndexingReachedItsRegionLimitUseExplicit : UiText.PlaceTheCaretOnAPairedCSSDelimiter ), UiText.PairedCSSBracket, false );
            },
            token );
        token.ThrowIfCancellationRequested();
        if ( !Selections.IsCurrentCode( context ) )
        {
            GlobalStatus.Text = UiText.SourceOrCaretChangedPairedSourceNavigationWasNot;
            return;
        }
        SelectSourceRange( context.Editor, context.Buffer, target.Range );
        GlobalStatus.Text = target.Empty ? UiText.SelfClosingTagNoSeparateClosingTag : css ? UiText.PairedCSSBracket : UiText.Format( UiText.PairedXMLTag, target.Name );
    }

    /// <summary>Opens the local resource or fragment that the reference at the caret names; binary targets show their metadata.</summary>
    private async Task FollowSourceReferenceAsync( SourceContext context, BookResource resource, bool css, CancellationToken token )
    {
        var html = !context.Book.IsEpub && resource.IsContent;
        var reference = await Task.Run( () => SourceCaretNavigation.ReferenceAt( context.Text, context.Caret, css, html, token ), token );
        token.ThrowIfCancellationRequested();
        var destination = SourceNavigation.Resolve( context.Book, context.Buffer.Path, reference.Value );
        if ( !Selections.IsCurrentCode( context ) )
        {
            GlobalStatus.Text = UiText.SourceOrCaretChangedReferenceNavigationWasNotApplied;
            return;
        }
        var targetResource = context.Book.GetResource( destination.Path );
        if ( !targetResource.IsText )
        {
            ShowResourceInspection( new( context.Buffer.Side, destination.Path ) );
            GlobalStatus.Text = UiText.Format( UiText.ReadOnlyResourceMetadata, context.Buffer.Side, destination.Path );
            return;
        }
        var target = Selections.CaptureSource( Session.Open( context.Buffer.Side, destination.Path ) );
        SourceSpan range = new( 0, 0 );
        if ( destination.Fragment is { } id )
        {
            if ( target.Buffer.Error is not null )
            {
                throw new InvalidDataException( UiText.TheTargetSourceHasAnInvalidDraftFixIt );
            }

            range = await Task.Run( () => SourceNavigation.FindId( target.Text, id, !context.Book.IsEpub && targetResource.IsContent, token ), token );
        }
        token.ThrowIfCancellationRequested();
        if ( !Selections.IsCurrentCode( context ) || !target.DraftUnchanged )
        {
            GlobalStatus.Text = UiText.SourceOrTargetChangedReferenceNavigationWasNotApplied;
            return;
        }
        State.ViewFor( context.Buffer.Side, destination.Path ).Editor = EditorView.Code;
        await OpenExplorerLocationAsync( new DocumentLocation( context.Buffer.Side, destination.Path )
        {
            SourceOffset = range.Offset
        } );
        if ( token.IsCancellationRequested || !Selections.OwnsSource( target ) || !target.DraftUnchanged || !Views[ context.Buffer.Side ].Editors.TryGetValue( destination.Path, out var targetEditor ) )
            return;
        SelectSourceRange( targetEditor, target.Buffer, range );
        GlobalStatus.Text = UiText.Format( UiText.LocalReferenceOpened, context.Buffer.Side, destination.Path, destination.Fragment is null ? "" : " #" + destination.Fragment );
    }

    private void SelectSourceRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range )
    {
        CodeView.Tools.GetValueOrDefault( editor )?.Features.Reveal( range.Offset, range.Length );
        editor.Select( range.Offset, range.Length );
        editor.CaretOffset = range.Offset;
        editor.TextArea.Focus();
        Linked.RevealCodeCaret( buffer.Side, editor );
    }

    private void AttachSourceNavigation( NativeCodeEditor editor, SourceBuffer buffer )
    {
        EventHandler<KeyEventArgs> handler = ( _, e ) => Events.Start( async () =>
        {
            var id = _commandRouter.Shortcut( e, true );
            if ( id is null )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            SourceNavigationTask = ExecuteAsync( id );
            await SourceNavigationTask;
        } );
        editor.AddHandler( KeyDownEvent, handler, RoutingStrategies.Tunnel );
        Views.Register( () => editor.RemoveHandler( KeyDownEvent, handler ) );
    }

    private async Task FindSourceAsync( bool replace )
    {
        await FocusToolAsync( WorkspaceDockingState.FindPane );
        _findPanel.FocusSource( replace );
    }
}
