using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task PasteContentAsync( PasteMode? requested = null ) => RunContentDialogAsync( "paste",
        async ( context, work ) =>
    {
        var acrossBlocks = AcrossDesignBlocks( context.Selection.Design );
        var resumeEditing = acrossBlocks || !ContentUsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var content = await ClipboardService.ReadAsync( this, work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var preview = await Task.Run( () => ClipboardSanitizer.Prepare( content, PasteMode.SupportedFormatting, context.Profile, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var mode = requested ?? await Dialogs.PasteAsync( this, preview ).ConfigureAwait(false);
        if ( mode is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.PasteContextChanged;
            return;
        }
        var applied = await TransformContentAsync( context.Selection,
            ( source, _, _, ct ) =>
            {
                var range = ContentTextRange( context.Selection );
                if ( acrossBlocks )
                {
                    var reduced = SourceParagraphKeys.ReplaceAcrossBlocks( source, range.Anchor, range.Active, "", ct );
                    return SourcePaste.Apply( reduced.Text, reduced.Anchor, reduced.Active, content, mode.Value, context.Profile, ct );
                }
                return SourcePaste.Apply( source, range.Anchor, range.Active, content, mode.Value, context.Profile, ct );
            },
            UiText.PasteAddedToDraft,
            Current ).ConfigureAwait(false);
        if ( applied && resumeEditing )
        {
            ResumeContentParagraph( context.Selection.Source.Buffer );
        }

        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    /// <summary>
    /// Reads a table from the clipboard, previews its size before insertion and inserts it after the block at the caret as one draft
    /// change. Cancelling or a changed selection leaves the source and selection as they were.
    /// </summary>
    private Task InsertClipboardTableAsync() => RunContentDialogAsync( "table-from-clipboard",
        async ( context, work ) =>
    {
        var content = await ClipboardService.ReadAsync( this, work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var table = await Task.Run( () => ClipboardTables.Read( content, work.Token ), work.Token ).ConfigureAwait(false);
        if ( await Dialogs.ClipboardTableAsync( this, table ).ConfigureAwait(false) is not { } headerRow || !work.IsCurrent )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.PasteContextChanged;
            return;
        }

        await TransformContentAsync( context.Selection,
            ( source, anchor, active, ct ) => SourceTables.InsertRows( source, anchor, active, table, headerRow, context.Profile, ct ),
            UiText.TableUpdatedDraft,
            Current ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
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
            if ( !paste || ContentUsesCode || Views[ State.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await ExecuteAsync( "paste" ).ConfigureAwait(false);
        } ),
            RoutingStrategies.Tunnel );
        AddHandler( TextBox.PastingFromClipboardEvent,
            ( _, args ) => Events.Start( async () =>
        {
            if ( args.Source is not DesignParagraphTextBox )
                return;
            args.Handled = true;
            await ExecuteAsync( "paste" ).ConfigureAwait(false);
        } ),
            RoutingStrategies.Bubble );
    }
}
