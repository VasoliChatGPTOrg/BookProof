using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The pane owns dialogs and opening resources. Navigation validates the captured editor across awaits.</summary>
public interface ISourceNavigationHost
{
    SourceSelectionState Selections { get; }

    Task<( int Line, int Column )?> ChooseLineAsync( string path, int[] lengths, int line, int column );

    Task<NativeCodeEditor?> OpenCodeAsync( DocumentLocation location );

    void Inspect( BookSide side, string path );

    void SelectRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range );

    void Report( string message );
}

public sealed class SourceNavigator( ISourceNavigationHost host )
{
    public async Task NavigateAsync( SourceContext context, SourceAction action, CancellationToken token )
    {
        if ( action == SourceAction.GoToLine )
        {
            await GoToSourceLineAsync( context, token );
            return;
        }
        var resource = context.Book.GetResource( context.Buffer.Path );
        var css = SourceEditingSession.GrammarFor( resource ) == SourceGrammar.Css;
        if ( action is SourceAction.MatchTag or SourceAction.MatchBracket )
        {
            host.Report( SourceEditingText.FindingThePairedSourceTagOrBracket );
            await MatchSourcePairAsync( context, css, token );
            return;
        }
        host.Report( SourceEditingText.ResolvingALocalSourceReference );
        await FollowSourceReferenceAsync( context, resource, css, token );
    }

    /// <summary>Moves the caret to a chosen line and column when the source and caret did not change while the dialog was open.</summary>
    private async Task GoToSourceLineAsync( SourceContext context, CancellationToken token )
    {
        var caret = context.Editor.TextArea.Caret;
        var lengths = context.Editor.Document.Lines.Select( line => line.Length ).ToArray();
        var result = await host.ChooseLineAsync( context.Buffer.Path, lengths, caret.Line, caret.Column );
        if ( result is not { } choice || token.IsCancellationRequested )
            return;
        if ( !host.Selections.IsCurrentCode( context ) )
        {
            host.Report( SourceEditingText.SourceOrCaretChangedRetryGoToLineFrom );
            return;
        }
        var target = SourceNavigation.AtLine( context.Text, choice.Line, choice.Column );
        host.SelectRange( context.Editor, context.Buffer, new( target.Offset, 0 ) );
        host.Report( ControlsText.Format( SourceEditingText.SourcePositionStatus, context.Buffer.Side, context.Buffer.Path, target.Line, target.Column ) );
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
                return new SourceTagTarget( layout.MatchAt( caret ) ?? throw new InvalidDataException( layout.Truncated ? SourceEditingText.CSSBracketIndexingReachedItsRegionLimitUseExplicit : SourceEditingText.PlaceTheCaretOnAPairedCSSDelimiter ), SourceEditingText.PairedCSSBracket, false );
            },
            token );
        token.ThrowIfCancellationRequested();
        if ( !host.Selections.IsCurrentCode( context ) )
        {
            host.Report( SourceEditingText.SourceOrCaretChangedPairedSourceNavigationWasNot );
            return;
        }
        host.SelectRange( context.Editor, context.Buffer, target.Range );
        host.Report( target.Empty ? SourceEditingText.SelfClosingTagNoSeparateClosingTag : css ? SourceEditingText.PairedCSSBracket : ControlsText.Format( SourceEditingText.PairedXMLTag, target.Name ) );
    }

    /// <summary>Opens the local resource or fragment that the reference at the caret names; binary targets show their metadata.</summary>
    private async Task FollowSourceReferenceAsync( SourceContext context, BookResource resource, bool css, CancellationToken token )
    {
        var html = !context.Book.IsEpub && resource.IsContent;
        var reference = await Task.Run( () => SourceCaretNavigation.ReferenceAt( context.Text, context.Caret, css, html, token ), token );
        token.ThrowIfCancellationRequested();
        var destination = SourceNavigation.Resolve( context.Book, context.Buffer.Path, reference.Value );
        if ( !host.Selections.IsCurrentCode( context ) )
        {
            host.Report( SourceEditingText.SourceOrCaretChangedReferenceNavigationWasNotApplied );
            return;
        }
        var targetResource = context.Book.GetResource( destination.Path );
        if ( !targetResource.IsText )
        {
            host.Inspect( context.Buffer.Side, destination.Path );
            host.Report( ControlsText.Format( SourceEditingText.ReadOnlyResourceMetadata, context.Buffer.Side, destination.Path ) );
            return;
        }
        var target = host.Selections.CaptureSource( context.Session.Open( context.Buffer.Side, destination.Path ) );
        SourceSpan range = new( 0, 0 );
        if ( destination.Fragment is { } id )
        {
            if ( target.Buffer.Error is not null )
            {
                throw new InvalidDataException( SourceEditingText.TheTargetSourceHasAnInvalidDraftFixIt );
            }

            range = await Task.Run( () => SourceNavigation.FindId( target.Text, id, !context.Book.IsEpub && targetResource.IsContent, token ), token );
        }
        token.ThrowIfCancellationRequested();
        if ( !host.Selections.IsCurrentCode( context ) || !target.DraftUnchanged )
        {
            host.Report( SourceEditingText.SourceOrTargetChangedReferenceNavigationWasNotApplied );
            return;
        }
        context.Session.Workspace.ViewFor( context.Buffer.Side, destination.Path ).Editor = EditorView.Code;
        var targetEditor = await host.OpenCodeAsync( new DocumentLocation( context.Buffer.Side, destination.Path )
        {
            SourceOffset = range.Offset
        } );
        if ( token.IsCancellationRequested || !host.Selections.OwnsSource( target ) || !target.DraftUnchanged || targetEditor is null )
            return;
        host.SelectRange( targetEditor, target.Buffer, range );
        host.Report( ControlsText.Format( SourceEditingText.LocalReferenceOpened, context.Buffer.Side, destination.Path, destination.Fragment is null ? "" : " #" + destination.Fragment ) );
    }
}
