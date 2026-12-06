using Avalonia.Input;
using Avalonia.Interactivity;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _sourceWork = new();

    internal Task SourceNavigationTask { get; private set; } = Task.CompletedTask;

    private string? SourceNavigationUnavailable( string command )
    {
        var book = Session.BookFor( State.ActiveSide );
        if ( PdfFocused || book is null || State.ActivePath is null || State.Editor == EditorView.Design || !Views[ State.ActiveSide ].Editors.ContainsKey( State.ActivePath! ) )
            return UiText.UseCodeOrSplitInATextualBookResource;
        var resource = book.FindResource( State.ActivePath );
        if ( resource is null )
            return UiText.UseCodeOrSplitInATextualBookResource;
        var grammar = SourceSyntax.GrammarFor( resource );
        if ( command == "source-match-tag" && grammar is not ( SourceGrammar.Xml or SourceGrammar.Xhtml ) || command == "source-match-bracket" && grammar == SourceGrammar.PlainText )
            return UiText.MatchingTagsRequiresXMLOrXHTMLSource;
        if ( command == "source-replace" && Session.Open( State.ActiveSide, State.ActivePath ).ReadOnly )
            return UiText.ThisSourceIsReadOnlyUseFindToInspect;
        return null;
    }

    private void CancelSourceWork() => _sourceWork.Cancel();

    private async Task NavigateSourceAsync( string command )
    {
        if ( Refused( SourceNavigationUnavailable( command ) ) )
            return;
        var context = CaptureSourceContext();
        using var operation = _sourceWork.Begin();
        try
        {
            if ( command == "source-go-line" )
            {
                await GoToSourceLineAsync( context ).ConfigureAwait(false);
                return;
            }
            var resource = context.Book.GetResource( context.Buffer.Path );
            var css = SourceSyntax.GrammarFor( resource ) == SourceGrammar.Css;
            if ( command is "source-match-tag" or "source-match-bracket" )
            {
                GlobalStatus.Text = UiText.FindingThePairedSourceTagOrBracket;
                await MatchSourcePairAsync( context, css, operation.Token ).ConfigureAwait(false);
                return;
            }
            GlobalStatus.Text = UiText.ResolvingALocalSourceReference;
            await FollowSourceReferenceAsync( context, resource, css, operation.Token ).ConfigureAwait(false);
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
    private async Task GoToSourceLineAsync( SourceContext context )
    {
        var current = new SourceLineChoice( context.Editor.TextArea.Caret.Line, context.Editor.TextArea.Caret.Column );
        var lengths = context.Editor.Document.Lines.Select( line => line.Length ).ToArray();
        var choice = await Dialogs.SourceLineAsync( this, context.Buffer.Path, lengths, current ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( !CurrentSourceContext( context ) )
        {
            GlobalStatus.Text = UiText.SourceOrCaretChangedRetryGoToLineFrom;
            return;
        }
        var target = Vipl.BookProof.Core.SourceNavigation.AtLine( context.Text, choice.Line, choice.Column );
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
                    return Vipl.BookProof.Core.SourceNavigation.MatchingTag( context.Text, caret, token );
                var layout = SourceLayout.Analyze( context.Text, true, token );
                return new SourceTagTarget( layout.MatchAt( caret ) ?? throw new InvalidDataException( layout.Truncated ? UiText.CSSBracketIndexingReachedItsRegionLimitUseExplicit : UiText.PlaceTheCaretOnAPairedCSSDelimiter ), UiText.PairedCSSBracket, false );
            },
            token ).ConfigureAwait(false);
        if ( !CurrentSourceContext( context ) )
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
        var reference = await Task.Run( () => Vipl.BookProof.Core.SourceNavigation.ReferenceAt( context.Text, context.Caret, css, html, token ), token ).ConfigureAwait(false);
        var destination = Vipl.BookProof.Core.SourceNavigation.Resolve( context.Book, context.Buffer.Path, reference.Value );
        if ( !CurrentSourceContext( context ) )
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
        var target = CaptureSource( Session.Open( context.Buffer.Side, destination.Path ) );
        SourceSpan range = new( 0, 0 );
        if ( destination.Fragment is { } id )
        {
            if ( target.Buffer.Error is not null )
            {
                throw new InvalidDataException( UiText.TheTargetSourceHasAnInvalidDraftFixIt );
            }

            range = await Task.Run( () => Vipl.BookProof.Core.SourceNavigation.FindId( target.Text, id, !context.Book.IsEpub && targetResource.IsContent, token ), token ).ConfigureAwait(false);
        }
        if ( !CurrentSourceContext( context ) || !target.DraftUnchanged )
        {
            GlobalStatus.Text = UiText.SourceOrTargetChangedReferenceNavigationWasNotApplied;
            return;
        }
        State.ViewFor( context.Buffer.Side, destination.Path ).Editor = EditorView.Code;
        await OpenExplorerLocationAsync( new DocumentLocation( context.Buffer.Side, destination.Path )
        {
            SourceOffset = range.Offset
        } ).ConfigureAwait(false);
        if ( !OwnsSource( target ) || !target.DraftUnchanged || !Views[ context.Buffer.Side ].Editors.TryGetValue( destination.Path, out var targetEditor ) )
            return;
        SelectSourceRange( targetEditor, target.Buffer, range );
        GlobalStatus.Text = UiText.Format( UiText.LocalReferenceOpened, context.Buffer.Side, destination.Path, ( destination.Fragment is null ? "" : " #" + destination.Fragment ) );
    }

    private void SelectSourceRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range )
    {
        SourceFeatures.GetValueOrDefault( editor )?.Reveal( range.Offset, range.Length );
        editor.Select( range.Offset, range.Length );
        editor.CaretOffset = range.Offset;
        editor.TextArea.Focus();
        RevealCodeCaret( buffer.Side, editor );
    }

    private void AttachSourceNavigation( NativeCodeEditor editor, SourceBuffer buffer )
    {
        EventHandler<KeyEventArgs> handler = ( _, e ) => Events.Start( async () =>
        {
            var id = CommandRouter.Shortcut( e, true );
            if ( id is null )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            SourceNavigationTask = ExecuteAsync( id );
            await SourceNavigationTask.ConfigureAwait(false);
        } );
        editor.AddHandler( KeyDownEvent, handler, RoutingStrategies.Tunnel );
        Views.Register( () => editor.RemoveHandler( KeyDownEvent, handler ) );
    }

    private async Task FindSourceAsync( bool replace )
    {
        if ( Refused( SourceNavigationUnavailable( replace ? "source-replace" : "source-find" ) ) )
            return;
        await FocusToolAsync( WorkspaceDockingState.FindPane ).ConfigureAwait(false);
        _findPanel.FocusSource( replace );
    }
}
