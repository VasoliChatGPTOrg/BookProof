using Avalonia.Input;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task PasteContentAsync() => RunContentDialogAsync( "paste",
        async ( context, work ) =>
    {
        var content = await ClipboardService.ReadAsync( this, work.Token );
        if ( !Current() )
            return;
        var preview = await Task.Run( () => ClipboardSanitizer.Prepare( content, PasteMode.SupportedFormatting, context.Profile, work.Token ), work.Token );
        if ( !Current() )
            return;
        var mode = await Dialogs.PasteAsync( this, preview );
        if ( mode is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.PasteContextChanged;
            return;
        }
        await TransformContentAsync( context.Selection,
            ( source, anchor, active, ct ) => SourcePaste.Apply( source, anchor, active, content, mode.Value, context.Profile, ct ),
            UiText.PasteAddedToDraft,
            Current );

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private void RegisterPasteCommands() => _commandRouter.Register( "paste", PasteContentAsync, ContentEditingUnavailable );

    private void AttachPasteShortcuts()
    {
        AddHandler( KeyDownEvent,
            async ( _, args ) =>
        {
            var paste = args.Key == Key.V && ShortcutConvention.Current.IsCommand( args.KeyModifiers ) && !args.KeyModifiers.HasFlag( KeyModifiers.Alt ) ||
                args.Key == Key.Insert && args.KeyModifiers == KeyModifiers.Shift;
            if ( !paste || ContentUsesCode || Views[ State.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await ExecuteAsync( "paste" );
        },
            RoutingStrategies.Tunnel );
        AddHandler( TextBox.PastingFromClipboardEvent, async ( _, args ) =>
        {
            if ( args.Source is not DesignParagraphTextBox )
                return;
            args.Handled = true;
            await ExecuteAsync( "paste" );
        }, RoutingStrategies.Bubble );
    }
}
