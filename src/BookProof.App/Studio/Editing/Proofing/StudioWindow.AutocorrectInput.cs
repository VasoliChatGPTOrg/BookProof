using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Vipl.BookProof.App.Dialogs.Proofing;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditAutocorrectOptionsAsync() => RunProofingProjectDialogAsync( "autocorrect-options",
        async ( _, _, isCurrent, _ ) =>
    {
        var before = State.Autocorrect;
        var dialog = new AutocorrectOptionsDialog( before );
        if ( await dialog.ShowDialog<AutocorrectOptions?>( this ).ConfigureAwait(false) is { } choice && isCurrent() && choice != before )
        {
            ChangeProofingSettings( () => State.Autocorrect = choice );
        }
    } );

    private void AttachCodeAutocorrect( NativeCodeEditor editor, SourceBuffer buffer ) => AttachTypedAutocorrect( editor.TextArea,
        () => false,
        boundary =>
    {
        if ( _rendering.Suppressed || buffer.Error is not null || buffer.ReadOnly || editor.SelectionLength > 0 || !Views.IsCurrent( buffer, editor ) ||
            !State.Autocorrect.AcceptsBoundary( boundary ) || State.AutocorrectRules.Count == 0 )
            return false;
        var fallback = Session.BookFor( buffer.Side )?.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var change = State.Autocorrect.ForXhtmlBoundary( editor.Text, editor.CaretOffset, boundary, fallback, State.AutocorrectRules );
        if ( change is null )
            return false;
        editor.Document.Replace( change.Start, change.Length, change.After );
        editor.CaretOffset = change.Start + change.After.Length;
        return true;
    } );

    private void AttachDesignAutocorrect( DesignParagraphTextBox editor, SourceBuffer buffer, Func<string?> language ) =>
        AttachTypedAutocorrect( editor,
            () => DesignCompositionActive( editor ),
            boundary =>
        {
            if ( _rendering.Suppressed || buffer.Error is not null || buffer.ReadOnly || editor.IsReadOnly || editor.SelectionStart != editor.SelectionEnd )
                return false;
            var text = editor.Text ?? "";
            var fallback = Session.BookFor( buffer.Side )?.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
            var change = State.Autocorrect.ForTypedBoundary( text, editor.CaretIndex, boundary, language() ?? fallback, State.AutocorrectRules );
            if ( change is null )
                return false;
            editor.Text = text[ .. change.Start ] + change.After + text[ ( change.Start + change.Length ) .. ];
            editor.CaretIndex = editor.SelectionStart = editor.SelectionEnd = change.Start + change.After.Length;
            return true;
        } );

    private static bool DesignCompositionActive( Control editor ) =>
        editor.GetVisualDescendants().OfType<TextPresenter>().Any( presenter => !string.IsNullOrEmpty( presenter.PreeditText ) );

    private static void AttachTypedAutocorrect( Control editor, Func<bool> composing, Func<string, bool> replace )
    {
        var armed = false;
        editor.AddHandler( KeyDownEvent,
            ( _, args ) => armed = ( args.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift ) &&
            args.Key is Key.Space or Key.OemPeriod or Key.OemComma or Key.OemSemicolon or Key.OemQuestion or Key.D1 && !composing(),
            RoutingStrategies.Tunnel );
        editor.AddHandler( KeyUpEvent, ( _, _ ) => armed = false, RoutingStrategies.Tunnel );
        editor.LostFocus += ( _, _ ) => armed = false;
        editor.AddHandler( TextInputEvent,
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
