using Avalonia.Threading;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string SourceToolPane = "source";

    private SourceBuffer? _sourcePanelBuffer;
    private readonly SuppressionScope _sourcePanelSyncing = new();

    /// <summary>The editor of the source tool, which shows the active text resource's live draft.</summary>
    internal TextEditor SourcePanelEditor { get; } = new()
    {
        Name = "StudioSourcePanelEditor",
        ShowLineNumbers = true,
        MinHeight = 160
    };

    private void AttachSourcePanel()
    {
        SourcePanelEditor.TextChanged += ( _, _ ) =>
        {
            if ( _sourcePanelSyncing.Suppressed || _sourcePanelBuffer is not { ReadOnly: false } buffer || SourcePanelEditor.Text == buffer.Draft )
                return;
            Session.UpdateDraft( buffer, SourcePanelEditor.Text );
        };
        SourcePanelEditor.TextArea.Caret.PositionChanged += ( _, _ ) =>
        {
            if ( _sourcePanelSyncing.Suppressed || _sourcePanelBuffer is not { } buffer || !Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) )
                return;
            // The main code view follows the tool's caret without taking focus, so both show the same source position.
            code.CaretOffset = Math.Min( SourcePanelEditor.CaretOffset, code.Text.Length );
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

    private void OnSourcePanelBufferChanged( object? sender, EventArgs e ) => Dispatcher.UIThread.Post( ShowSourcePanelText );

    private void ShowSourcePanelText()
    {
        var text = _sourcePanelBuffer?.Draft ?? "";
        SourcePanelEditor.IsReadOnly = _sourcePanelBuffer is not { ReadOnly: false };
        if ( SourcePanelEditor.Text == text )
            return;
        using ( _sourcePanelSyncing.Enter() )
        {
            var caret = Math.Min( SourcePanelEditor.CaretOffset, text.Length );
            SourcePanelEditor.Text = text;
            SourcePanelEditor.CaretOffset = caret;
        }
    }
}
