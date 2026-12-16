using Avalonia.Automation;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Shares one session draft across split and floating Code editors (#578, #579).</summary>
public static class SecondaryCodeView
{
    /// <summary>
    /// A Code view of the document's draft that is not its first view, released with the owner <paramref name="releaseWith"/>
    /// registers it with: it writes every edit to the shared draft and follows the
    /// draft when the other view or a command changes it, keeping its own caret where the text allows.
    /// </summary>
    public static NativeCodeEditor Create( EditingSession session,
        SourceBuffer buffer,
        string name,
        Func<bool> suppressed,
        Action<NativeCodeEditor, SourceGrammar> configure,
        Action<Action> releaseWith )
    {
        var state = session.Workspace.ViewFor( buffer.Side, buffer.Path );
        var syntax = SourceEditingSession.GrammarFor( session.BookFor( buffer.Side )!.GetResource( buffer.Path ) );
        var view = new NativeCodeEditor
        {
            Text = buffer.Draft,
            IsReadOnly = buffer.ReadOnly,
            ShowLineNumbers = true,
            FontFamily = Mono,
            FontSize = state.SourceFontSize * state.SourceZoom * state.Zoom,
            WordWrap = false,
            Tag = new DocumentLocation( buffer.Side, buffer.Path ),
            Classes = { StudioClasses.CodeSurface }
        };
        configure( view, syntax );
        view.Document.UndoStack.SizeLimit = 0;
        AutomationProperties.SetName( view, name );
        AutomationProperties.SetName( view.TextArea, name );
        view.TextChanged += ( _, _ ) =>
        {
            if ( suppressed() || buffer.ReadOnly || view.Text == buffer.Draft )
                return;
            session.UpdateDraft( buffer, view.Text );
        };
        buffer.Changed += FollowDraft;
        releaseWith( () => buffer.Changed -= FollowDraft );
        return view;

        void FollowDraft( object? sender, EventArgs args )
        {
            if ( view.Text == buffer.Draft )
                return;
            var selection = SourceSelection.Capture( view );
            view.Text = buffer.Draft;
            selection.Clamp( view.Document.TextLength ).Restore( view );
        }
    }
}
