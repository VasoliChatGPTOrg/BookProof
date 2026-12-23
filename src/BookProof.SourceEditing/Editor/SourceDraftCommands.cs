namespace Vipl.BookProof.SourceEditing;

/// <summary>Applies formatting, cleanup and structural edits to the selected draft after checking the live target.</summary>
public sealed partial class SourceDraftCommands( ISourceCommandHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private SourceSelectionState Selections => host.Selections;

    private async Task FormatSourceAsync()
    {
        if ( host.CommandRefused( "format-source" ) )
            return;
        var buffer = host.ActiveBuffer ?? Session.Open( BookSide.Revision, State.ActivePath! );
        var settings = State.ViewFor( buffer.Side, buffer.Path ).SourceFormat;
        if ( host.ActiveSourceIsCss )
        {
            await FormatConfiguredSourceAsync( buffer, settings ?? new(), true );
            return;
        }
        if ( _sourceScope is not null )
        {
            await TransformScopedSourceAsync( "format-source", SourceEditingText.FormatSource, false );
            return;
        }
        if ( settings is not null )
        {
            await FormatConfiguredSourceAsync( buffer, settings, false );
            return;
        }
        var result = SourceFormatting.FormatXhtml( buffer.Draft );
        if ( result.Edits.Count == 0 )
        {
            host.ShowStatus( SourceEditingText.SourceAttributesAreAlreadyFormatted );
            return;
        }
        await host.ReplaceSourceAsync( buffer, result.Text, result.MapOffset );
        host.ShowStatus( ControlsText.Format( SourceEditingText.SourceTagAttributesFormattedTextWhitespacePreserved, host.UndoShortcut ) );
    }

    /// <summary>Refuses a command that would add elements the active profile does not permit, before the draft changes.</summary>
    private bool ProfileRefusesElements( params string[] tags )
    {
        if ( ProfileElementsUnavailable( tags ) is not { } reason )
            return false;
        host.ShowStatus( reason );
        return true;
    }

    public string? ProfileElementsUnavailable( string[] tags ) => CheckElements( Session.Project.Profile.AllowedElements, tags );

    // The profile may still be invalid while the user is editing it. Missing rules must refuse all tags.
    private static string? CheckElements( IReadOnlySet<string>? allowed, string[] tags )
    {
        if ( allowed is not null && Array.TrueForAll( tags, allowed.Contains ) )
            return null;
        var refused = tags.Where( tag => allowed?.Contains( tag ) != true ).Select( tag => "<" + tag + ">" );
        return ControlsText.Format( SourceEditingText.TheActiveProfileDoesNotPermitElements, string.Join( ", ", refused ) );
    }

    private async Task CleanSourceAsync()
    {
        if ( host.CommandRefused( "clean-html" ) )
            return;
        if ( _sourceScope is not null )
        {
            await TransformScopedSourceAsync( "clean-html", SourceEditingText.PreviewCleanHTML, true );
            return;
        }
        var snapshot = Selections.CaptureSource( Session.Open( BookSide.Revision, State.ActivePath! ) );
        var preview = await host.CleanupAsync( snapshot.Text );
        if ( preview is null || host.Closed )
            return;
        if ( !Selections.OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
        {
            host.ShowStatus( SourceEditingText.SourceContextChangedWhileTheCleanupPreviewWasOpen );
            return;
        }
        if ( preview.Before != snapshot.Text )
        {
            throw new InvalidDataException( SourceEditingText.TheCleanupPreviewDoesNotMatchThisDraft );
        }

        SourceText.ValidateXhtml( preview.After );
        if ( preview.Before == preview.After )
        {
            host.ShowStatus( SourceEditingText.NoCleanupChangesSelected );
            return;
        }
        await host.ReplaceSourceAsync( snapshot.Buffer, preview.After, preview.MapOffset );
        host.ShowStatus( ControlsText.Format( SourceEditingText.CleanupEditsPlacedInTheActiveDraft, preview.Changes.Count, host.UndoShortcut ) );
    }

    private async Task EditSourceStructureAsync( SourceTagEdit edit )
    {
        var command = edit.Id;
        if ( host.CommandRefused( command ) )
            return;
        var context = Selections.CaptureCode();
        var buffer = context.Buffer;
        var editor = context.Editor;
        string? tag = null;
        if ( edit.Prompt != SourceTagPrompt.None )
        {
            var wrap = edit.Prompt == SourceTagPrompt.Wrap;
            tag = await host.SourceTagAsync( wrap );
            if ( tag is null || host.Closed )
                return;
        }
        if ( !Selections.IsCurrentCode( context ) || host.CommandUnavailable( command ) is not null )
        {
            host.ShowStatus( SourceEditingText.SourceOrSelectionChangedRetryTheStructuralCommandFrom );
            return;
        }
        if ( tag is not null && ProfileRefusesElements( tag ) )
            return;
        var result = edit.Apply( buffer.Draft, context.Anchor, context.Caret, tag );
        if ( result.Text == buffer.Draft )
        {
            host.ShowStatus( SourceEditingText.SourceStructureIsUnchanged );
            return;
        }
        editor.Document.Replace( 0, editor.Document.TextLength, result.Text );
        new SourceSelection( result.Anchor, result.Active ).Restore( editor, true );
        host.ShowStatus( ControlsText.Format( SourceEditingText.SourceStructureUpdatedInTheActiveDraft, host.UndoShortcut ) );
    }
}
