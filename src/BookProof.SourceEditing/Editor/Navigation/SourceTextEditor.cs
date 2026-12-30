using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The Code editor. AvaloniaEdit draws its text itself and tells the system nothing about it, so this one describes itself to a screen reader (#709).</summary>
internal sealed class SourceTextEditor() : TextEditor( new SourceTextArea() )
{
    protected override Type StyleKeyOverride => typeof( TextEditor );

    private sealed class SourceTextArea : TextArea
    {
        protected override Type StyleKeyOverride => typeof( TextArea );

        protected override AutomationPeer OnCreateAutomationPeer() => new CaretLinePeer( this );
    }

    /// <summary>
    /// An edit field whose value is the line of the caret. The system asks for a value as a whole and has no way to ask for a part of it, and a chapter
    /// is too long to hear at every step. A move to another line tells its text; typing in a line does not repeat it.
    /// </summary>
    private sealed class CaretLinePeer : ControlAutomationPeer, IValueProvider
    {
        private readonly TextArea _area;
        private int _lineNumber;
        private string _told;

        public CaretLinePeer( TextArea area ) : base( area )
        {
            _area = area;
            ( _lineNumber, _told ) = ( area.Caret.Line, Value );
            area.Caret.PositionChanged += ( _, _ ) => TellLine();
        }

        public bool IsReadOnly => _area.IsReadOnly;

        public string Value => Line is { } line ? _area.Document.GetText( line ) : "";

        private DocumentLine? Line => _area.Document is { } document && _area.Caret.Line <= document.LineCount ? document.GetLineByNumber( _area.Caret.Line ) : null;

        /// <summary>Dictation and other tools write the line through the document, so the edit joins the draft and its history.</summary>
        public void SetValue( string? value )
        {
            if ( !IsReadOnly && Line is { } line )
            {
                _area.Document.Replace( line, value ?? "" );
            }
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;

        private void TellLine()
        {
            if ( _area.Caret.Line == _lineNumber )
                return;
            _lineNumber = _area.Caret.Line;
            var before = _told;
            _told = Value;
            RaisePropertyChangedEvent( ValuePatternIdentifiers.ValueProperty, before, _told );
        }
    }
}
