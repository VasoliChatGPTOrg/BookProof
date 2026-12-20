using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SourceToolPanel? _sourceTool;

    internal TextEditor SourcePanelEditor => _sourceTool!.Editor;

    private SourceToolPanel CreateSourceTool() =>
        _sourceTool = new( () => Session, buffer => Views[ buffer.Side ].Editors.GetValueOrDefault( buffer.Path ) );
}
