using Avalonia.Input;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task PasteContentAsync( PasteMode? requested = null ) => RunContentDialogAsync( "paste",
        async ( context, work ) =>
    {
        var resumeEditing = !ContentUsesCode && _activeText?.IsKeyboardFocusWithin == true;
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
        var applied = await TransformContentAsync( context.Selection,
            ( source, _, _, ct ) =>
            {
                var range = ContentTextRange( context.Selection );
                return SourcePaste.Apply( source, range.Anchor, range.Active, content, mode.Value, context.Profile, ct );
            },
            UiText.PasteAddedToDraft,
            Current );
        if ( applied && resumeEditing )
        {
            ResumeContentParagraph( context.Selection.Source.Buffer );
        }

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private void RegisterPasteCommands()
    {
        _commandRouter.Register( "paste", () => PasteContentAsync(), ContentEditingUnavailable );
        _commandRouter.Register( "paste-plain", () => PasteContentAsync( PasteMode.PlainText ), ContentEditingUnavailable );
    }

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
