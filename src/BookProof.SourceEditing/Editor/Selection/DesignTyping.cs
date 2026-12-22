using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>What typing in Design needs from the workspace: whether it can edit now, and the paragraph in which typing goes on (#581).</summary>
public interface IDesignTypingHost
{
    SourceSelectionState Selections { get; }
    SourceContentEdits ContentEdits { get; }

    /// <summary>Why the selected content cannot be edited now, or null.</summary>
    string? EditingUnavailable();

    void ResumeParagraph( SourceBuffer buffer );

    void ShowStatus( string message );
}

/// <summary>Edits the source for keys pressed in Design: breaks and joins at the caret, and a range across paragraphs.</summary>
public sealed class DesignTyping( IDesignTypingHost host )
{
    public Task BreakAsync( bool soft ) => EditParagraphAsync( input =>
    {
        var range = input.Design?.Active.SourceOffset is null ? SourceSelectionState.TextRange( input ) : input.Range;
        return SourceParagraphKeys.Break( input.Source.Text, range.Anchor, range.Active, soft );
    },
        soft ? SourceEditingText.DesignSoftBreakInserted : SourceEditingText.DesignParagraphBreakInserted );

    /// <summary>Joins the paragraph that opens at <paramref name="opening"/> with the one before or after it.</summary>
    public Task MergeAsync( int opening, bool backward ) =>
        EditParagraphAsync( input => SourceParagraphKeys.Merge( input.Source.Text, opening, backward ), SourceEditingText.DesignParagraphsMerged );

    public Task BreakRangeAsync( bool soft ) => EditRangeAsync( ( source, start, end, token ) => SourceParagraphKeys.Break( source, start, end, soft, token ) );

    /// <summary>Replaces a range that spans paragraphs with <paramref name="value"/> in the first of them.</summary>
    public Task ReplaceRangeAsync( string value ) =>
        EditRangeAsync( ( source, start, end, token ) => SourceParagraphKeys.ReplaceAcrossBlocks( source, start, end, value, token ) );

    /// <summary>A key at the caret edits before the next key arrives, so its result is found here and not in the background.</summary>
    private Task EditParagraphAsync( Func<ContentSelection, SourceStructureResult?> transform, string status ) => EditAsync( async input =>
    {
        if ( transform( input ) is not { } result || !await host.ContentEdits.ApplyAsync( input, result ) )
            return false;
        host.ShowStatus( status );
        return true;
    } );

    private Task EditRangeAsync( Func<string, int, int, CancellationToken, SourceStructureResult> transform ) =>
        EditAsync( input => host.ContentEdits.TransformAsync( input, transform, SourceEditingText.DesignRangeEdited ) );

    private async Task EditAsync( Func<ContentSelection, Task<bool>> edit )
    {
        if ( host.EditingUnavailable() is { } reason )
        {
            host.ShowStatus( reason );
            return;
        }

        var input = host.Selections.Capture();
        try
        {
            if ( await edit( input ) )
            {
                host.ResumeParagraph( input.Source.Buffer );
            }
        }
        catch ( InvalidDataException error )
        {
            host.ShowStatus( error.Message );
        }
    }
}
