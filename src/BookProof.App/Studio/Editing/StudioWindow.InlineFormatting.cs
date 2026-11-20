using Avalonia.Input;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> InlineCommandIds = [ "bold", "italic", "underline", "strikethrough" ];

    private sealed record InlineSelection( SourceSnapshot Source, SourceSelection Range, DocumentSelection? Design );

    private Control InlineFormattingControls() => Row( InlineCommandIds.Select( id =>
        IconCommand( id, StudioCommandCatalog.Definitions.Single( definition => definition.Id == id ).Title, id ) ).ToArray() );

    private bool InlineUsesCode => State.Editor == EditorView.Code ||
        State.Editor == EditorView.Split && State.ActivePath is { } path && State.ViewFor( State.ActiveSide, path ).ActiveSubview == EditorView.Code;

    private string? InlineFormattingUnavailable()
    {
        if ( _pdfFocused || !WritableHtmlSelected || ActiveBuffer is not { ReadOnly: false } buffer )
            return UiText.SelectAWritableRevisionXHTMLResourceFirst;
        if ( buffer.Error is not null )
            return UiText.FixTheInvalidSourceDraftBeforeTransformingIt;
        if ( InlineUsesCode )
            return Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var editor ) && editor.SelectionLength > 0 ? null : UiText.SelectTextForInlineFormatting;
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        return selection is not null && selection.Anchor != selection.Active ? null : UiText.SelectTextForInlineFormatting;
    }

    private void UpdateInlineCommands()
    {
        if ( Mockup || !_actionsAttached || Session is null )
            return;
        foreach ( var id in InlineCommandIds )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = CommandUnavailable( id ) is null;
            }
        }
    }

    private InlineSelection CaptureInlineSelection()
    {
        var buffer = ActiveBuffer!;
        if ( InlineUsesCode )
        {
            var context = CaptureSourceContext();
            return new( context, new( context.Anchor, context.Caret ), null );
        }
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection!;
        var range = new SourceSelection( ResolveSourceOffset( buffer, selection.Anchor, 0 ), ResolveSourceOffset( buffer, selection.Active, 0 ) );
        return new( CaptureSource( buffer ), range, selection );
    }

    private async Task ToggleInlineFormattingAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var input = CaptureInlineSelection();
        var format = command switch
        {
            "bold" => InlineFormat.Bold,
            "italic" => InlineFormat.Italic,
            "underline" => InlineFormat.Underline,
            _ => InlineFormat.Strikethrough
        };
        using var work = _sourceWork.Begin();
        SourceStructureResult result;
        try
        {
            result = await Task.Run( () => SourceInlineFormatting.Toggle( input.Source.Text, input.Range.Anchor, input.Range.Active, format, work.Token ), work.Token );
        }
        catch ( OperationCanceledException ) when ( work.Token.IsCancellationRequested )
        {
            return;
        }
        if ( !work.IsCurrent || !OwnsSource( input.Source ) || !input.Source.DraftUnchanged )
            return;
        if ( !await ApplyInlineResultAsync( input, result ) )
            return;
        GlobalStatus.Text = UiText.InlineFormattingUpdatedDraft;
        UpdateDocumentStatus();
    }

    private async Task<bool> ApplyInlineResultAsync( InlineSelection input, SourceStructureResult result )
    {
        var buffer = input.Source.Buffer;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        if ( input.Source is SourceContext code )
        {
            if ( !InlineUsesCode || !CurrentSourceContext( code ) )
                return false;
            code.Editor.Document.Replace( 0, code.Editor.Document.TextLength, result.Text );
            new SourceSelection( result.Anchor, result.Active ).Restore( code.Editor, true );
        }
        else
        {
            if ( InlineUsesCode || view.Selection != input.Design )
                return false;
            Session.UpdateDraft( buffer, result.Text );
            view.Selection = new( SourceLocation( buffer, result.Anchor ), SourceLocation( buffer, result.Active ) );
            view.Position = view.Selection.Active;
            view.SelectionStart = Math.Min( result.Anchor, result.Active );
            view.SelectionEnd = Math.Max( result.Anchor, result.Active );
            await RefreshLiveAsync( false );
        }
        return true;
    }

    private void RegisterInlineFormattingCommands() => _commandRouter.Register( InlineCommandIds.ToArray(), ToggleInlineFormattingAsync, _ => InlineFormattingUnavailable() );

    private void AttachInlineFormattingShortcuts()
    {
        AddHandler( KeyDownEvent,
            async ( _, args ) =>
        {
            var id = CommandRouter.Shortcut( args );
            if ( id is null || !InlineCommandIds.Contains( id ) || Views[ State.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await ExecuteAsync( id );
        },
            RoutingStrategies.Tunnel );
    }
}
