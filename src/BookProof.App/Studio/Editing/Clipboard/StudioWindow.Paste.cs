using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task PasteContentAsync( PasteMode? requested = null ) => ContentEdits.RunDialogAsync( "paste",
        async ( context, work ) =>
    {
        var acrossBlocks = DesignRangeController.AcrossBlocks( context.Selection.Design );
        var resumeEditing = acrossBlocks || !Selections.UsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var content = await ClipboardService.ReadAsync( this, work.Token );
        if ( !Current() )
            return;
        var preview = await Task.Run( () => ClipboardSanitizer.Prepare( content, PasteMode.SupportedFormatting, context.Profile, work.Token ), work.Token );
        if ( !Current() )
            return;
        var mode = requested ?? await Dialogs.PasteAsync( this, preview );
        if ( mode is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.PasteContextChanged;
            return;
        }
        var applied = await ContentEdits.TransformAsync( context.Selection,
            ( source, _, _, ct ) =>
            {
                var range = SourceSelectionState.TextRange( context.Selection );
                if ( !acrossBlocks )
                    return SourcePaste.Apply( source, range.Anchor, range.Active, content, mode.Value, context.Profile, ct );
                var reduced = SourceParagraphKeys.ReplaceAcrossBlocks( source, range.Anchor, range.Active, "", ct );
                return SourcePaste.Apply( reduced.Text, reduced.Anchor, reduced.Active, content, mode.Value, context.Profile, ct );
            },
            UiText.PasteAddedToDraft,
            Current );
        if ( applied && resumeEditing )
        {
            ResumeContentParagraph( context.Selection.Source.Buffer );
        }

        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    /// <summary>
    /// Reads a table from the clipboard, previews its size before insertion and inserts it after the block at the caret as one draft
    /// change. Cancelling or a changed selection leaves the source and selection as they were.
    /// </summary>
    private Task InsertClipboardTableAsync() => ContentEdits.RunDialogAsync( "table-from-clipboard",
        async ( context, work ) =>
    {
        var content = await ClipboardService.ReadAsync( this, work.Token );
        if ( !Current() )
            return;
        var table = await Task.Run( () => ClipboardTables.Read( content, work.Token ), work.Token );
        if ( await Dialogs.ClipboardTableAsync( this, table ) is not { } headerRow || !work.IsCurrent )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.PasteContextChanged;
            return;
        }

        await ContentEdits.TransformAsync( context.Selection,
            ( source, anchor, active, ct ) => SourceTables.InsertRows( source, anchor, active, table, headerRow, context.Profile, ct ),
            RichContentText.TableUpdatedDraft,
            Current );
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private void RegisterPasteCommands()
    {
        _commandRouter.Register( "table-from-clipboard", InsertClipboardTableAsync, ContentEditingUnavailable );
        _commandRouter.Register( "paste", () => PasteContentAsync(), ContentEditingUnavailable );
        _commandRouter.Register( "paste-plain", () => PasteContentAsync( PasteMode.PlainText ), ContentEditingUnavailable );
    }

    private void AttachPasteShortcuts()
    {
        AddHandler( KeyDownEvent,
            ( _, args ) => Events.Start( async () =>
        {
            var paste = args.Key == Key.V && ShortcutConvention.Current.IsCommand( args.KeyModifiers ) && !args.KeyModifiers.HasFlag( KeyModifiers.Alt ) ||
                args is { Key: Key.Insert, KeyModifiers: KeyModifiers.Shift };
            if ( !paste || Selections.UsesCode || Views[ State.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await ExecuteAsync( "paste" );
        } ),
            RoutingStrategies.Tunnel );
        AddHandler( TextBox.PastingFromClipboardEvent,
            ( _, args ) => Events.Start( async () =>
        {
            if ( args.Source is not DesignParagraphTextBox )
                return;
            args.Handled = true;
            await ExecuteAsync( "paste" );
        } ),
            RoutingStrategies.Bubble );
    }
}
