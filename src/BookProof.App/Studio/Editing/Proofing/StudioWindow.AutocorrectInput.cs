using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private AutocorrectInput TypedCorrections => field ??= new( () => Session, () => _rendering.Suppressed );

    private void AttachCodeAutocorrect( NativeCodeEditor editor, SourceBuffer buffer ) => TypedCorrections.AttachCode( editor.TextArea,
        buffer,
        () => editor.SelectionLength == 0 && Views.IsCurrent( buffer, editor ),
        () => editor.Text,
        () => editor.CaretOffset,
        change =>
    {
        editor.Document.Replace( change.Start, change.Length, change.After );
        editor.CaretOffset = change.Start + change.After.Length;
    } );

    private void AttachDesignAutocorrect( DesignParagraphTextBox editor, SourceBuffer buffer, Func<string?> language ) =>
        TypedCorrections.AttachDesign( editor, buffer, language, () => DesignCompositionActive( editor ) );

    private static bool DesignCompositionActive( Control editor ) =>
        editor.GetVisualDescendants().OfType<TextPresenter>().Any( presenter => !string.IsNullOrEmpty( presenter.PreeditText ) );
}
