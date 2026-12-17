using Avalonia.Threading;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Shares the active draft with the main code view without transferring focus.</summary>
public sealed class SourceToolPanel
{
    private readonly Func<EditingSession> _session;
    private SourceBuffer? _buffer;
    private readonly SuppressionScope _syncing = new();

    /// <summary>The editor of the source tool, which shows the active text resource's live draft.</summary>
    public TextEditor Editor { get; } = new()
    {
        Name = "StudioSourcePanelEditor",
        ShowLineNumbers = true,
        MinHeight = 160
    };

    public SourceToolPanel( Func<EditingSession> session, Func<SourceBuffer, TextEditor?> mainEditor )
    {
        _session = session;
        Editor.TextChanged += ( _, _ ) =>
        {
            if ( _syncing.Suppressed || _buffer is not { ReadOnly: false } buffer || Editor.Text == buffer.Draft )
                return;
            _session().UpdateDraft( buffer, Editor.Text );
        };
        Editor.TextArea.Caret.PositionChanged += ( _, _ ) =>
        {
            if ( _syncing.Suppressed || _buffer is not { } buffer || mainEditor( buffer ) is not { } code )
                return;
            // The main code view follows the tool's caret without taking focus, so both show the same source position.
            code.CaretOffset = Math.Min( Editor.CaretOffset, code.Text.Length );
        };
    }

    /// <summary>
    /// Shows the active text resource in the source tool. Both edit the same live buffer, so an invalid draft stays in the buffer and
    /// hiding the tool changes neither the draft nor the main document view.
    /// </summary>
    public void Refresh()
    {
        var session = _session();
        var state = session.Workspace;
        var buffer = session.FindBuffer( state.ActiveSide, state.ActivePath ) ?? ( state.ActivePath is { } path && session.BookFor( state.ActiveSide ) is { } book && book.FindResource( path ) is { IsText: true }
            ? session.Open( state.ActiveSide, path )
            : null );
        Show( buffer );
    }

    public void Show( SourceBuffer? buffer )
    {
        if ( !ReferenceEquals( buffer, _buffer ) )
        {
            if ( _buffer is { } previous )
            {
                previous.Changed -= OnBufferChanged;
            }

            _buffer = buffer;
            if ( buffer is not null )
            {
                buffer.Changed += OnBufferChanged;
            }
        }

        ShowText();
    }

    private void OnBufferChanged( object? sender, EventArgs e ) => Dispatcher.UIThread.Post( ShowText );

    private void ShowText()
    {
        var text = _buffer?.Draft ?? "";
        Editor.IsReadOnly = _buffer is not { ReadOnly: false };
        if ( Editor.Text == text )
            return;
        using ( _syncing.Enter() )
        {
            var caret = Math.Min( Editor.CaretOffset, text.Length );
            Editor.Text = text;
            Editor.CaretOffset = caret;
        }
    }
}
