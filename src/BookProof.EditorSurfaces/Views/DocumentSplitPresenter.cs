using Avalonia.Input;
using Avalonia.Interactivity;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>
/// A second view of one open document, to the right of its first view or below it (#578), on the view ownership of #583. Both
/// views show the document's one draft and share its history, so an edit in either appears in the other and one Undo serves
/// both; the second view shows Code, Design or both of its own choice and keeps its own caret and place. Each open document
/// keeps its own split (#623), shown while it is the pane's document, and the splits are saved with the workspace.
/// </summary>
public sealed class DocumentSplitPresenter( IDocumentSplitHost host )
{
    private SecondDocumentView? _shown;

    /// <summary>The keyboard was in the second view that the pane has given up, so the view in its place takes it over.</summary>
    private bool _focused;

    private EditingSession Session => host.Session;

    /// <summary>The Code editor of the second view while it shows one.</summary>
    public NativeCodeEditor? SecondCodeView => _shown?.Code;

    public static string Identity( SourceBuffer buffer ) =>
        ControlsText.Format( DocumentSurfacesText.SecondViewIdentity, buffer.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, buffer.Path );

    /// <summary>Remembers the caret and the place of the second view with the reading of its pane.</summary>
    public void Capture() => _shown?.Capture();

    /// <summary>Shows them again once the pane is laid out.</summary>
    public void Restore()
    {
        _shown?.Restore();
        if ( !_focused )
            return;
        _focused = false;
        _shown?.Focus();
    }

    /// <summary>The split document's first view beside or above its second view, when the pane shows that one document.</summary>
    public Control Compose( Control first, SourceBuffer[] buffers )
    {
        var state = Session.Workspace;
        first.AddHandler( InputElement.GotFocusEvent, ( _, _ ) => host.Linked.WorkInPane(), RoutingStrategies.Bubble, true );
        // In the entire-EPUB scope the pane shows every document; the second view is the active document's (#623).
        var buffer = buffers is [ var only ] ? only : buffers.FirstOrDefault( candidate => candidate.Side == state.ActiveSide && candidate.Path == state.ActivePath );
        if ( state.Mode != WorkMode.Edit || buffer is null || state.SplitOf( buffer.Side, buffer.Path ) is not { } split )
        {
            if ( _focused )
            {
                host.FocusDocument();
            }

            return first;
        }

        // A style sheet has no Design to show.
        var designable = Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is not null;
        SecondDocumentView second = new( host, buffer, designable ? split : split with
        {
            View = EditorView.Code
        } );
        var pane = SecondPane( second, designable );
        LinkedSplitLayout layout = new( split.Orientation == DocumentSplitOrientation.Down,
            split.Ratio,
            first,
            pane,
            ratio => state.DivideSplit( buffer.Side, buffer.Path, ratio ),
            StudioClasses.Markers.DocumentSplit,
            DocumentSurfacesText.ResizeDocumentViews );
        _shown = second;
        host.Views[ buffer.Side ].Second = pane;
        host.Views.Own( layout );
        host.Views.Register( Release );
        return layout.Grid;

        void Release()
        {
            _focused |= pane.IsKeyboardFocusWithin;
            host.Views[ buffer.Side ].Second = null;
            second.Dispose();
            if ( ReferenceEquals( _shown, second ) )
            {
                _shown = null;
            }
        }
    }

    /// <summary>The second view under a header that names it, chooses what it shows and closes it.</summary>
    private DockPanel SecondPane( SecondDocumentView second, bool designable )
    {
        var buffer = second.Buffer;
        var caption = DocumentPanes.SourceHeaderLabel( DocumentSurfacesText.SecondView, StudioClasses.SourceFilename );
        TrimmingRow header = new( caption, Glyph( "split" ), caption, Row( DocumentViewCommands.Editors.Select( Choice ) ), host.CloseButton() );
        DockPanel.SetDock( header, Dock.Top );
        return new()
        {
            LastChildFill = true,
            Children = { header, second.Content }
        };

        // The pane is built again on every refresh, so these controls carry an element name rather than a registered one.
        Control Choice( ( string Id, string TitleKey, string Icon ) editor )
        {
            var view = DocumentViewCommands.EditorFor( editor.Id );
            var title = ControlsText.Format( DocumentSurfacesText.SecondViewShows, view switch
            {
                EditorView.Code => DocumentSurfacesText.SecondViewCode,
                EditorView.Split => DocumentSurfacesText.Split,
                _ => DocumentSurfacesText.SecondViewDesign
            } );
            var choice = DocumentPanes.EditorChoice( "StudioSecondView" + view, title, editor.Icon, view, view == second.Shown, () => Show( buffer, view ) );
            choice.IsEnabled = designable || view == EditorView.Code;
            return choice;
        }
    }

    private void Show( SourceBuffer buffer, EditorView view )
    {
        if ( !Session.Workspace.ShowSecondView( buffer.Side, buffer.Path, view ) )
            return;
        Session.Touch();
        host.Refresh();
    }
}
