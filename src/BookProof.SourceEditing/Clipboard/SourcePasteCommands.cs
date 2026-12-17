using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Read and preview clipboard data without allowing a delayed result to overwrite a newer selection.</summary>
public sealed class SourcePasteCommands( SourceContentEdits edits,
    Func<CancellationToken, Task<ClipboardContent>> read,
    Func<SanitizedClipboard, Task<PasteMode?>> choose,
    Func<DocumentSelection?, bool> acrossBlocks,
    Func<bool> editingParagraph,
    Action<SourceBuffer> resume,
    Action<string> report,
    Func<string, string> text )
{
    public void Register<T, TTable>( CommandRegistry<T> router,
        Func<string?> unavailable,
        Func<ClipboardContent, CancellationToken, TTable> parse,
        Func<TTable, Task<bool?>> preview,
        Func<string, int, int, TTable, bool, ValidationProfile, CancellationToken, SourceStructureResult> insert,
        Func<string> tableStatus ) where T : ICommandDeclaration
    {
        router.Register( "table-from-clipboard", PasteTableAsync, unavailable );
        router.Register( "paste", () => PasteAsync( null ), unavailable );
        router.Register( "paste-plain", () => PasteAsync( PasteMode.PlainText ), unavailable );
        return;

        Task PasteTableAsync() => RunAsync( "table-from-clipboard",
            false,
            ( content, _, ct ) => parse( content, ct ),
            preview,
            ( context, _, table, header, ct ) => insert( context.Selection.Source.Text, context.Selection.Range.Anchor,
                context.Selection.Range.Active, table, header, context.Profile, ct ),
            tableStatus );
    }

    private Task PasteAsync( PasteMode? requested ) => RunAsync( "paste",
        true,
        ( content, profile, ct ) => ClipboardSanitizer.Prepare( content, PasteMode.SupportedFormatting, profile, ct ),
        preview => requested is null ? choose( preview ) : Task.FromResult( requested ),
        ( context, content, _, mode, ct ) =>
        {
            var range = SourceSelectionState.TextRange( context.Selection );
            var source = context.Selection.Source.Text;
            if ( !acrossBlocks( context.Selection.Design ) )
                return SourcePaste.Apply( source, range.Anchor, range.Active, content, mode, context.Profile, ct );
            var reduced = SourceParagraphKeys.ReplaceAcrossBlocks( source, range.Anchor, range.Active, "", ct );
            return SourcePaste.Apply( reduced.Text, reduced.Anchor, reduced.Active, content, mode, context.Profile, ct );
        },
        () => text( "PasteAddedToDraft" ) );

    private Task RunAsync<TPreview, TChoice>( string command,
        bool restoreFocus,
        Func<ClipboardContent, ValidationProfile, CancellationToken, TPreview> prepare,
        Func<TPreview, Task<TChoice?>> confirm,
        Func<ContentDialogContext, ClipboardContent, TPreview, TChoice, CancellationToken, SourceStructureResult> transform,
        Func<string> status ) where TChoice : struct => edits.RunDialogAsync( command,
            async ( context, work ) =>
    {
        var resumeEditing = restoreFocus && ( acrossBlocks( context.Selection.Design ) || editingParagraph() );
        var content = await read( work.Token );
        if ( !Current() )
            return;
        var preview = await Task.Run( () => prepare( content, context.Profile, work.Token ), work.Token );
        if ( !Current() || await confirm( preview ) is not { } choice || !work.IsCurrent )
            return;
        if ( !Current() )
        {
            report( text( "PasteContextChanged" ) );
            return;
        }
        var applied = await edits.TransformAsync( context.Selection, ( _, _, _, ct ) => transform( context, content, preview, choice, ct ), status(), Current );
        if ( applied && resumeEditing )
        {
            resume( context.Selection.Source.Buffer );
        }
        return;

        bool Current() => work.IsCurrent && edits.IsCurrent( context );
    } );
}
