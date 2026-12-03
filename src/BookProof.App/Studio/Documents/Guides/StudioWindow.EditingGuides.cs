using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void ToggleBlockBoundaries()
    {
        State.ShowBlockBoundaries = !State.ShowBlockBoundaries;
        foreach ( var flow in Views.DesignFlows )
        {
            flow.ShowBlockBoundaries = State.ShowBlockBoundaries;
        }
        UpdateEditorContext();
    }

    private Task ToggleEditingGuideAsync( string command )
    {
        if ( command == "formatting-marks" )
        {
            State.ShowFormattingMarks = !State.ShowFormattingMarks;
        }
        else
        {
            State.ShowWhitespace = !State.ShowWhitespace;
        }
        foreach ( var editor in Views.Editors )
        {
            ApplyCodeGuides( editor );
        }
        foreach ( var ( _, block ) in Views.Blocks )
        {
            if ( EditableDesignParagraph.DisplayOf( block ) is DesignTextBlock display )
            {
                display.Guides = new( State.ShowWhitespace, State.ShowFormattingMarks, display.Guides?.Ink ?? display.Foreground ?? Brushes.Black );
                if ( block is EditableDesignParagraph { Editor: DesignParagraphTextBox editor } )
                {
                    editor.Guides = display.Guides;
                }
            }
        }
        UpdateEditorContext();
        GlobalStatus.Text = command == "formatting-marks"
            ? State.ShowFormattingMarks ? UiText.FormattingMarksShown : UiText.FormattingMarksHidden
            : State.ShowWhitespace ? UiText.WhitespaceShown : UiText.WhitespaceHidden;
        return Task.CompletedTask;
    }

    private void ApplyCodeGuides( NativeCodeEditor editor )
    {
        editor.Options.ShowSpaces = State.ShowWhitespace;
        editor.Options.ShowTabs = State.ShowWhitespace;
        editor.Options.ShowEndOfLine = State.ShowFormattingMarks;
        editor.Options.ShowBoxForControlCharacters = State.ShowFormattingMarks;
    }
}
