namespace Vipl.BookProof.SourceEditing;

/// <summary>Resolves a Code or Design language target and checks it again after each asynchronous operation.</summary>
public sealed class SourceLanguageEditor( ISourceCommandHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private SourceSelectionState Selections => host.Selections;

    private sealed record LanguageContext( SourceSnapshot Source, string Profile, EditorView Editor, ParagraphSelection? Paragraph );

    private bool CurrentLanguageContext( LanguageContext context, bool document )
    {
        if ( !Selections.OwnsSource( context.Source ) || !context.Source.DraftUnchanged || State.Editor != context.Editor || host.ValidationProfileKey() != context.Profile )
            return false;
        return document || ( context.Source is SourceContext code
            ? Selections.UsesCode && host.IsCurrent( code.Buffer, code.Editor ) && SourceSelectionState.SameSelection( code.Editor, code.Caret, code.Start, code.Length )
            : !Selections.UsesCode && host.StyleSelection == context.Paragraph );
    }

    public async Task EditLanguageAsync( bool document, LatestOperation.Ticket work )
    {
        if ( host.CommandRefused( document ? SourceLanguageCommands.Document : SourceLanguageCommands.Element ) )
            return;
        host.CancelSynchronization();
        var context = CaptureLanguageContext();
        host.ShowStatus( SourceEditingText.ReadingTheLanguageTarget );
        var target = await Task.Run( () => DescribeLanguageTarget( context, document, work.Token ), work.Token );
        if ( !Current( SourceEditingText.LanguageTargetChangedSelectTheCurrentTargetAndRetry ) )
            return;
        var profile = ValidationProfile.FromJson( context.Profile );
        var canSet = profile.AllowedElements.Contains( target.LocalName ) && SourceLanguage.AllowsAttributes( profile );
        var choice = await host.LanguageAsync( context.Source.Buffer.Path, target, canSet );
        if ( choice is null )
        {
            host.ShowStatus( SourceEditingText.LanguageEditCanceled );
            return;
        }
        var changed = SourceEditingText.SourceProfileOrSelectionChangedTheLanguageEditWas;
        if ( !Current( changed ) )
            return;
        var preview = await Task.Run( () => SourceLanguage.Preview( context.Source.Text, target, choice, profile, work.Token ), work.Token );
        if ( !Current( changed ) )
            return;
        if ( preview.Changes.Count == 0 )
        {
            host.ShowStatus( SourceEditingText.TargetLanguageIsUnchanged );
            return;
        }
        ApplyLanguagePreview( context, preview );
        host.ShowStatus( ControlsText.Format( SourceEditingText.LanguageUpdatedInTheActiveDraftUndoRestoresIt, document ? SourceEditingText.LanguageDocumentTarget : ControlsText.Format( SourceEditingText.ElementTarget, target.Name ) ) );
        return;

        bool Current( string refusal )
        {
            if ( !work.IsCurrent )
                return false;
            if ( CurrentLanguageContext( context, document ) )
                return true;
            host.ShowStatus( refusal );
            return false;
        }
    }

    /// <summary>The active revision draft, Code selection or Design paragraph and profile that a language edit targets.</summary>
    private LanguageContext CaptureLanguageContext()
    {
        var buffer = Session.Open( BookSide.Revision, State.ActivePath! );
        var source = Selections.UsesCode && host.RevisionEditor( buffer.Path ) is { } editor
            ? Selections.ReadCode( buffer, editor, Session.Project.After! ) : Selections.CaptureSource( buffer );
        return new( source, host.ValidationProfileKey(), State.Editor, host.StyleSelection );
    }

    /// <summary>The document root, the Code selection's element, or the Design paragraph's exact source element.</summary>
    private static SourceLanguageTarget DescribeLanguageTarget( LanguageContext context, bool document, CancellationToken token )
    {
        var code = context.Source as SourceContext;
        var source = context.Source.Text;
        if ( document || code is not null )
        {
            return SourceLanguage.Describe( source, code?.Anchor ?? 0, code?.Caret ?? 0, document, token );
        }

        using var model = new DesignDocument( source );
        if ( context.Paragraph is null || context.Paragraph.Index < 0 || context.Paragraph.Index >= model.Blocks.Count || DesignDocument.SourceStart( model.Blocks[ context.Paragraph.Index ] ) is not { } offset )
        {
            throw new InvalidDataException( SourceEditingText.TheSelectedParagraphHasNoExactSourceTarget );
        }

        return SourceLanguage.Describe( source, offset, offset, ct: token );
    }

    /// <summary>Writes the language preview into the draft and keeps the Code selection and Design paragraph on the same target.</summary>
    private void ApplyLanguagePreview( LanguageContext context, SourceCleanupPreview preview )
    {
        var buffer = context.Source.Buffer;
        Session.UpdateDraft( buffer, preview.After );
        if ( context.Source is SourceContext code && host.IsCurrent( buffer, code.Editor ) )
        {
            new SourceSelection( preview.MapOffset( code.Anchor ), preview.MapOffset( code.Caret ) ).Restore( code.Editor, true );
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
