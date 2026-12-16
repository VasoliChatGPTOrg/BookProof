using NativeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Resolves a Code or Design language target and checks it again after each asynchronous operation.</summary>
public sealed class SourceLanguageEditor( ISourceCommandHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private SourceSelectionState Selections => host.Selections;

    private sealed record LanguageContext( EditingSession Session,
        Book Book,
        SourceBuffer Buffer,
        string Text,
        int Revision,
        string Profile,
        EditorView Editor,
        int Anchor,
        int Active,
        NativeEditor? Code,
        int Caret,
        int Start,
        int Length,
        ParagraphSelection? Paragraph ) : SourceSnapshot( Session, Book, Buffer, Text, Revision );

    private bool CurrentLanguageContext( LanguageContext context, bool document ) => Selections.OwnsSource( context ) && context.DraftUnchanged && State.Editor == context.Editor && host.ValidationProfileKey() == context.Profile &&
        ( document || ( context.Code is not null ? Selections.UsesCode && host.IsCurrent( context.Buffer, context.Code ) && SourceSelectionState.SameSelection( context.Code, context.Caret, context.Start, context.Length ) : !Selections.UsesCode && host.StyleSelection == context.Paragraph ) );

    public async Task EditLanguageAsync( bool document, LatestOperation.Ticket work )
    {
        if ( host.CommandRefused( document ? SourceLanguageCommands.Document : SourceLanguageCommands.Element ) )
            return;
        host.CancelSynchronization();
        var context = CaptureLanguageContext();
        host.ShowStatus( SourceEditingText.ReadingTheLanguageTarget );
        var target = await Task.Run( () => DescribeLanguageTarget( context, document, work.Token ), work.Token );
        if ( !work.IsCurrent )
            return;
        if ( !CurrentLanguageContext( context, document ) )
        {
            host.ShowStatus( SourceEditingText.LanguageTargetChangedSelectTheCurrentTargetAndRetry );
            return;
        }
        var profile = ValidationProfile.FromJson( context.Profile );
        var canSet = profile.AllowedElements.Contains( target.LocalName ) && SourceLanguage.AllowsAttributes( profile );
        var choice = await host.LanguageAsync( context.Buffer.Path, target, canSet );
        if ( choice is null )
        {
            host.ShowStatus( SourceEditingText.LanguageEditCanceled );
            return;
        }
        if ( !work.IsCurrent )
            return;
        if ( !CurrentLanguageContext( context, document ) )
        {
            host.ShowStatus( SourceEditingText.SourceProfileOrSelectionChangedTheLanguageEditWas );
            return;
        }
        var preview = await Task.Run( () => SourceLanguage.Preview( context.Text, target, choice, profile, work.Token ), work.Token );
        if ( !work.IsCurrent )
            return;
        if ( !CurrentLanguageContext( context, document ) )
        {
            host.ShowStatus( SourceEditingText.SourceProfileOrSelectionChangedTheLanguageEditWas );
            return;
        }
        if ( preview.Changes.Count == 0 )
        {
            host.ShowStatus( SourceEditingText.TargetLanguageIsUnchanged );
            return;
        }
        ApplyLanguagePreview( context, preview );
        host.ShowStatus( ControlsText.Format( SourceEditingText.LanguageUpdatedInTheActiveDraftUndoRestoresIt, document ? SourceEditingText.LanguageDocumentTarget : ControlsText.Format( SourceEditingText.LanguageElementTarget, target.Name ) ) );
    }

    /// <summary>The active revision draft, Code selection or Design paragraph and profile that a language edit targets.</summary>
    private LanguageContext CaptureLanguageContext()
    {
        var buffer = Session.Open( BookSide.Revision, State.ActivePath! );
        var code = Selections.UsesCode ? host.RevisionEditor( buffer.Path ) : null;
        var selection = code is null ? default : SourceSelection.Capture( code );
        return new LanguageContext( Session,
            Session.Project.After!,
            buffer,
            buffer.Draft,
            buffer.Revision,
            host.ValidationProfileKey(),
            State.Editor,
            selection.Anchor,
            selection.Active,
            code,
            code?.CaretOffset ?? 0,
            code?.SelectionStart ?? 0,
            code?.SelectionLength ?? 0,
            host.StyleSelection );
    }

    /// <summary>The document root, the Code selection's element, or the Design paragraph's exact source element.</summary>
    private static SourceLanguageTarget DescribeLanguageTarget( LanguageContext context, bool document, CancellationToken token )
    {
        if ( document || context.Code is not null )
        {
            return SourceLanguage.Describe( context.Text, context.Anchor, context.Active, document, token );
        }

        using var model = new DesignDocument( context.Text );
        if ( context.Paragraph is null || context.Paragraph.Index < 0 || context.Paragraph.Index >= model.Blocks.Count || DesignDocument.SourceStart( model.Blocks[ context.Paragraph.Index ] ) is not { } offset )
        {
            throw new InvalidDataException( SourceEditingText.TheSelectedParagraphHasNoExactSourceTarget );
        }

        return SourceLanguage.Describe( context.Text, offset, offset, ct: token );
    }

    /// <summary>Writes the language preview into the draft and keeps the Code selection and Design paragraph on the same target.</summary>
    private void ApplyLanguagePreview( LanguageContext context, SourceCleanupPreview preview )
    {
        var buffer = context.Buffer;
        Session.UpdateDraft( buffer, preview.After );
        if ( context.Code is { } editor && host.IsCurrent( buffer, editor ) )
        {
            new SourceSelection( preview.MapOffset( context.Anchor ), preview.MapOffset( context.Active ) ).Restore( editor, true );
        }

        if ( context.Paragraph is not null )
        {
            host.StyleSelection = context.Paragraph with
            {
                Revision = buffer.Revision
            };
        }

        host.UpdateDocumentStatus();
        host.UpdateStyleInspector();
    }
}
