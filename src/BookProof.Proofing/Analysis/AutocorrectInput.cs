using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.Proofing;

/// <summary>Only a typed boundary may trigger a replacement. Paste, focus changes and input method composition disarm it.</summary>
public sealed class AutocorrectInput( Func<EditingSession> current, Func<bool> suppressed )
{
    public void AttachCode( Control editor, SourceBuffer buffer, Func<bool> ready, Func<string> text, Func<int> caret, Action<SourceCleanupChange> apply ) =>
        Attach( editor,
            () => false,
            boundary =>
    {
        if ( !CanEdit( buffer ) || !ready() )
            return false;
        var session = current();
        var state = session.Workspace;
        if ( !state.Autocorrect.AcceptsBoundary( boundary ) || state.AutocorrectRules.Count == 0 )
            return false;
        var change = state.Autocorrect.ForXhtmlBoundary( text(), caret(), boundary, Language( session, buffer ), state.AutocorrectRules );
        if ( change is null )
            return false;
        apply( change );
        return true;
    } );

    private bool CanEdit( SourceBuffer buffer ) => !suppressed() && buffer is { Error: null, ReadOnly: false };

    private static string? Language( EditingSession session, SourceBuffer buffer ) =>
        session.BookFor( buffer.Side )?.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;

    public void AttachDesign( TextBox editor, SourceBuffer buffer, Func<string?> language, Func<bool> composing ) =>
        Attach( editor,
            composing,
            boundary =>
        {
            if ( !CanEdit( buffer ) || editor.IsReadOnly || editor.SelectionStart != editor.SelectionEnd )
                return false;
            var session = current();
            var state = session.Workspace;
            var text = editor.Text ?? "";
            var change = state.Autocorrect.ForTypedBoundary( text, editor.CaretIndex, boundary, language() ?? Language( session, buffer ), state.AutocorrectRules );
            if ( change is null )
                return false;
            editor.Text = text[ .. change.Start ] + change.After + text[ ( change.Start + change.Length ) .. ];
            editor.CaretIndex = editor.SelectionStart = editor.SelectionEnd = change.Start + change.After.Length;
            return true;
        } );

    private static void Attach( Control editor, Func<bool> composing, Func<string, bool> replace )
    {
        var armed = false;
        editor.AddHandler( InputElement.KeyDownEvent,
            ( _, args ) => armed = args.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift &&
            args.Key is Key.Space or Key.OemPeriod or Key.OemComma or Key.OemSemicolon or Key.OemQuestion or Key.D1 && !composing(),
            RoutingStrategies.Tunnel );
        editor.AddHandler( InputElement.KeyUpEvent, ( _, _ ) => armed = false, RoutingStrategies.Tunnel );
        editor.LostFocus += ( _, _ ) => armed = false;
        editor.AddHandler( InputElement.TextInputEvent,
            ( _, args ) =>
        {
            var typed = armed;
            armed = false;
            if ( typed && args.Text is { Length: 1 } boundary && !composing() && replace( boundary ) )
            {
                args.Handled = true;
            }
        },
            RoutingStrategies.Tunnel );
    }
}
