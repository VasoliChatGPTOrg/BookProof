using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Panels;
using static Vipl.BookProof.Shell.Panels.DocumentSurface;

namespace Vipl.BookProof.Shell.Docking;

public interface IArrangementHost
{
    EditingSession Session { get; }
    StudioRibbonTab RibbonTab { get; }
    bool Closed { get; }

    void Arrange();

    void MeasureLayout();

    void SetMode( WorkMode mode );

    Task RefreshLayoutAsync();

    void RestoreReadingAndRibbon( StudioRibbonTab tab, bool collapsed );
}

/// <summary>Captures and restores the panel and document arrangements of presets, saved layouts and custom workspaces.</summary>
public sealed class WorkspaceArrangement<TWindow>( IArrangementHost host, DockTools<TWindow> dock, WorkspacePanelLayout panels,
    DocumentSurface document, TabControl inspector, SuppressionScope restoring ) where TWindow : ContentControl, IFloatingTool
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    /// <summary>The tool layout to return to while the editor is maximized; null when it is not.</summary>
    private WorkspaceToolLayout? _layoutBeforeMaximize;

    public bool EditorMaximized => _layoutBeforeMaximize is not null;

    /// <summary>
    /// Gives the whole workspace to the document panes and, on the second use, restores exactly the tool layout that was
    /// there before. No tab is closed and no document, draft or selection changes.
    /// </summary>
    public void ToggleEditorMaximized()
    {
        if ( _layoutBeforeMaximize is { } previous )
        {
            _layoutBeforeMaximize = null;
            using ( restoring.Enter() )
            {
                ApplyToolLayout( previous );
            }
            host.Arrange();
            return;
        }

        using ( restoring.Enter() )
        {
            _layoutBeforeMaximize = CaptureToolLayout();
        }
        panels.SetBottom( false, 0 );
        host.Arrange();
    }

    public WorkspaceToolLayout CaptureToolLayout()
    {
        var editor = document.Root;
        var result = WorkspaceToolLayout.Normalize( new()
        {
            NavigatorWidth = panels.NavigatorWidth,
            InspectorWidth = panels.InspectorWidth,
            BottomHeight = editor.RowDefinitions[ DocumentToolRow ].Height.Value > 0 ? editor.RowDefinitions[ DocumentToolRow ].Height.Value : State.ToolLayout?.BottomHeight ?? WorkspaceToolLayout.DefaultBottomHeight,
            BottomVisible = document.Bottom.IsVisible,
            NavigatorTab = dock.Navigator,
            InspectorTab = SelectedTab( inspector, InspectorTab.Text ),
            ToolTab = dock.Bottom
        } );
        if ( !restoring.Suppressed && _layoutBeforeMaximize is null )
        {
            State.ToolLayout = result;
        }

        return result;
    }

    public void ApplyToolLayout( WorkspaceToolLayout? saved )
    {
        var tools = WorkspaceToolLayout.Normalize( saved ?? new()
        {
            NavigatorTab = WorkspaceTabs.DefaultNavigator( State.Mode ),
            ToolTab = WorkspaceTabs.DefaultBottom( State.Mode )
        } );
        State.ToolLayout = tools;
        panels.RestoreWidths( tools );
        dock.Select( WorkspaceTabs.PaneId( tools.NavigatorTab ), false );
        SelectTab( inspector, tools.InspectorTab );
        dock.Select( WorkspaceTabs.PaneId( WorkspaceTabs.Available( tools.ToolTab, State.Mode ) ), false );
        panels.SetBottom( tools.BottomVisible, tools.BottomHeight );

        host.Arrange();
        host.MeasureLayout();
    }

    public WorkspaceLayoutPreset Capture()
    {
        var preset = new WorkspaceLayoutPreset
        {
            Docking = dock.Layout?.CaptureProjectState(),
            NavigatorPinned = State.NavigatorPinned,
            InspectorPinned = State.InspectorPinned,
            InspectorHidden = State.InspectorHidden,
            RibbonCollapsed = State.RibbonCollapsed,
            RibbonTab = host.RibbonTab,
            TwoWayWeights = [ .. State.SourcePaneWeights( 2 ) ],
            ThreeWayWeights = [ .. State.SourcePaneWeights( 3 ) ],
            Tools = CaptureToolLayout()
        };
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            if ( CurrentSourceView( side ) is var ( _, _, view ) )
            {
                preset.Sources[ side ] = new()
                {
                    Editor = view.Editor ?? EditorView.Design,
                    Stacked = State.StackedSplits.GetValueOrDefault( side ),
                    SplitRatio = view.SplitRatio
                };
            }
        }

        return WorkspaceLayouts.Normalize( preset, WorkspaceLayouts.Current( State ) );
    }

    /// <summary>Arranges the workspace as a preset describes: panels, source views, tool sizes, docking and the ribbon.</summary>
    public async Task ApplyAsync( WorkspaceLayoutKind kind, WorkspaceLayoutPreset preset )
    {
        var session = Session;
        using ( restoring.Enter() )
        {
            ApplyLayoutPanels( kind, preset );
            ApplyLayoutSources( preset );
            await host.RefreshLayoutAsync();
            if ( host.Closed || !ReferenceEquals( Session, session ) )
                return;
            ApplyToolLayout( preset.Tools );
            dock.Layout?.RestoreProjectSelections( preset.Docking );
            host.RestoreReadingAndRibbon( preset.RibbonTab, preset.RibbonCollapsed );
        }
    }

    /// <summary>Applies the preset's work mode, pins, Inspector visibility, pane weights and docking.</summary>
    private void ApplyLayoutPanels( WorkspaceLayoutKind kind, WorkspaceLayoutPreset preset )
    {
        State.ThreeWay = kind == WorkspaceLayoutKind.PdfCompare;
        host.SetMode( kind == WorkspaceLayoutKind.Edit ? WorkMode.Edit : WorkMode.Compare );
        State.NavigatorPinned = preset.NavigatorPinned;
        State.InspectorPinned = preset.InspectorPinned;
        State.InspectorHidden = preset.InspectorHidden;
        State.TwoWayPaneWeights = [ .. preset.TwoWayWeights ];
        State.ThreeWayPaneWeights = [ .. preset.ThreeWayWeights ];
        dock.Restore( preset.Docking );
    }

    /// <summary>The loaded book of a side, its current resource and that resource's view state.</summary>
    private ( Book Book, string Path, DocumentViewState View )? CurrentSourceView( BookSide side ) =>
        Session.BookFor( side ) is { } book && State.PeekResourceFor( side, book ) is { } path ? ( book, path, State.ViewFor( side, path ) ) : null;

    /// <summary>Applies each source's editor and split geometry to its current resource; resources without a document open in Code.</summary>
    private void ApplyLayoutSources( WorkspaceLayoutPreset preset )
    {
        foreach ( var ( side, source ) in preset.Sources )
        {
            if ( CurrentSourceView( side ) is not var ( book, path, view ) )
                continue;
            view.Editor = book.FindDocument( path ) is not null ? source.Editor : EditorView.Code;
            view.SplitRatio = source.SplitRatio;
            State.StackedSplits[ side ] = source.Stacked;
        }

        if ( State.ActivePath is { } active )
        {
            State.Editor = State.ViewFor( State.ActiveSide, active ).Editor ?? EditorView.Design;
        }
    }
}
