namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string SourceToolPane = "source";

    private readonly AvaloniaEdit.TextEditor _sourcePanelEditor = new()
    {
        Name = "StudioSourcePanelEditor",
        ShowLineNumbers = true,
        MinHeight = 160
    };

    private SourceBuffer? _sourcePanelBuffer;
    private bool _sourcePanelSyncing;

    /// <summary>The editor of the source tool, which shows the active text resource's live draft.</summary>
    internal AvaloniaEdit.TextEditor SourcePanelEditor => _sourcePanelEditor;

    private void AttachSourcePanel()
    {
        _sourcePanelEditor.TextChanged += ( _, _ ) =>
        {
            if ( _sourcePanelSyncing || _sourcePanelBuffer is not { ReadOnly: false } buffer || _sourcePanelEditor.Text == buffer.Draft )
                return;
            Session.UpdateDraft( buffer, _sourcePanelEditor.Text );
        };
        _sourcePanelEditor.TextArea.Caret.PositionChanged += ( _, _ ) =>
        {
            if ( _sourcePanelSyncing || _sourcePanelBuffer is not { } buffer || !Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) )
                return;
            // The main code view follows the tool's caret without taking focus, so both show the same source position.
            code.CaretOffset = Math.Min( _sourcePanelEditor.CaretOffset, code.Text.Length );
        };
    }

    /// <summary>
    /// Shows the active text resource in the source tool. Both edit the same live buffer, so an invalid draft stays in the buffer and
    /// hiding the tool changes neither the draft nor the main document view.
    /// </summary>
    private void UpdateSourcePanel()
    {
        var buffer = ActiveBuffer ?? ( State.ActivePath is { } path && Session.BookFor( State.ActiveSide ) is { } book && book.FindResource( path ) is { IsText: true }
            ? Session.Open( State.ActiveSide, path )
            : null );
        if ( !ReferenceEquals( buffer, _sourcePanelBuffer ) )
        {
            if ( _sourcePanelBuffer is { } previous )
            {
                previous.Changed -= OnSourcePanelBufferChanged;
            }

            _sourcePanelBuffer = buffer;
            if ( buffer is not null )
            {
                buffer.Changed += OnSourcePanelBufferChanged;
            }
        }

        ShowSourcePanelText();
    }

    private void OnSourcePanelBufferChanged( object? sender, EventArgs e ) => Avalonia.Threading.Dispatcher.UIThread.Post( ShowSourcePanelText );

    private void ShowSourcePanelText()
    {
        var text = _sourcePanelBuffer?.Draft ?? "";
        _sourcePanelEditor.IsReadOnly = _sourcePanelBuffer is not { ReadOnly: false };
        if ( _sourcePanelEditor.Text == text )
            return;
        _sourcePanelSyncing = true;
        try
        {
            var caret = Math.Min( _sourcePanelEditor.CaretOffset, text.Length );
            _sourcePanelEditor.Text = text;
            _sourcePanelEditor.CaretOffset = caret;
        }
        finally
        {
            _sourcePanelSyncing = false;
        }
    }
}
