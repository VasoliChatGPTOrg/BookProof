using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Read and preview clipboard data without allowing a delayed result to overwrite a newer selection.</summary>
public sealed class SourcePasteCommands( SourceContentEdits edits,
    Func<CancellationToken, Task<ClipboardContent>> read,
    Func<SanitizedClipboard, Task<PasteMode?>> choose,
    Func<DocumentSelection?, bool> acrossBlocks,
    Func<bool> editingParagraph,
    Action<SourceBuffer> resume,
    Func<string, string> text )
{
    private const string Paste = "paste";
    private const string PasteTable = "table-from-clipboard";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Content { get; } = [ ( Paste, "PasteWithOptions", "paste" ) ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Tables { get; } = [ ( PasteTable, "RibbonTableFromClipboard", "table" ) ];

    public void Register<T, TTable>( CommandRegistry<T> router,
        Func<string?> unavailable,
        Func<ClipboardContent, CancellationToken, TTable> parse,
        Func<TTable, Task<bool?>> preview,
        Func<string, int, int, TTable, bool, ValidationProfile, CancellationToken, SourceStructureResult> insert,
        Func<string> tableStatus ) where T : ICommandDeclaration
    {
        router.Register( PasteTable, PasteTableAsync, unavailable );
        router.Register( Paste, () => PasteAsync( null ), unavailable );
        router.Register( "paste-plain", () => PasteAsync( PasteMode.PlainText ), unavailable );
        return;

        Task PasteTableAsync() => RunAsync( PasteTable,
            false,
            ( content, _, ct ) => parse( content, ct ),
            preview,
            ( edit, _, table, header, ct ) => insert( edit.Text, edit.Anchor, edit.Active, table, header, edit.Profile, ct ),
            tableStatus );
    }

    private Task PasteAsync( PasteMode? requested ) => RunAsync( Paste,
        true,
        ( content, profile, ct ) => ClipboardSanitizer.Prepare( content, PasteMode.SupportedFormatting, profile, ct ),
        preview => requested is null ? choose( preview ) : Task.FromResult( requested ),
        ( edit, content, _, mode, ct ) =>
        {
            var ( anchor, active ) = edit.ReadInsertion();
            if ( !acrossBlocks( edit.DesignRange ) )
                return SourcePaste.Apply( edit.Text, anchor, active, content, mode, edit.Profile, ct );
            var reduced = SourceParagraphKeys.ReplaceAcrossBlocks( edit.Text, anchor, active, "", ct );
            return SourcePaste.Apply( reduced.Text, reduced.Anchor, reduced.Active, content, mode, edit.Profile, ct );
        },
        () => text( "PasteAddedToDraft" ) );

    private Task RunAsync<TPreview, TChoice>( string command,
        bool restoreFocus,
        Func<ClipboardContent, ValidationProfile, CancellationToken, TPreview> prepare,
        Func<TPreview, Task<TChoice?>> confirm,
        Func<IContentEdit, ClipboardContent, TPreview, TChoice, CancellationToken, SourceStructureResult> transform,
        Func<string> status ) where TChoice : struct => edits.RunAsync( command,
            async edit =>
    {
        var resumeEditing = restoreFocus && ( acrossBlocks( edit.DesignRange ) || editingParagraph() );
        var content = await read( edit.Cancellation );
        if ( !edit.IsCurrent )
            return;
        var preview = await Task.Run( () => prepare( content, edit.Profile, edit.Cancellation ), edit.Cancellation );
        if ( !edit.IsCurrent || await confirm( preview ) is not { } choice || !edit.CanApply( text( "PasteContextChanged" ) ) )
            return;
        if ( await edit.TransformAsync( ( _, _, _, ct ) => transform( edit, content, preview, choice, ct ), status() ) && resumeEditing )
        {
            resume( edit.Buffer );
        }
    } );
}
