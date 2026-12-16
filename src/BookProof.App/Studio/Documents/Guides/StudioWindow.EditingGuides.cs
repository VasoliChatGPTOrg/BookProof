using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void ApplyBoundaries()
    {
        foreach ( var flow in Views.DesignFlows )
        {
            flow.ShowBlockBoundaries = State.ShowBlockBoundaries;
        }
        UpdateEditorContext();
    }

    private void ApplyEditingGuides()
    {
        foreach ( var editor in Views.Editors )
        {
            ApplyCodeGuides( editor );
        }
        foreach ( var ( _, block ) in Views.Blocks )
        {
            EditableDesignParagraph.ShowGuides( block, State.ShowWhitespace, State.ShowFormattingMarks );
        }
        UpdateEditorContext();
    }

    private void ApplyCodeGuides( NativeCodeEditor editor )
    {
        editor.Options.ShowSpaces = State.ShowWhitespace;
        editor.Options.ShowTabs = State.ShowWhitespace;
        editor.Options.ShowEndOfLine = State.ShowFormattingMarks;
        editor.Options.ShowBoxForControlCharacters = State.ShowFormattingMarks;
    }
}
