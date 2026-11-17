namespace BookProof.Core;

public enum WorkMode
{
    Edit, Compare
}
public enum EditorView
{
    Code, Split, Design
}
public enum DocumentFlow
{
    Pages, Continuous
}
public enum BookViewScope
{
    CurrentHtml, EntireEpub
}
public enum BookSide
{
    Original, Revision
}
public enum SelectionDirection
{
    None, Forward, Backward
}
[ Flags ]
public enum SyncPanes
{
    Original = 1, Revision = 2, Pdf = 4, Books = Original | Revision, All = Books | Pdf
}
public enum SynchronizationMode
{
    Locked, Manual
}

/// <summary>A source location, independent of renderer coordinates or wrapped lines.</summary>
public sealed record DocumentLocation( BookSide Side, string Path, string? ElementId = null, int TextOffset = 0 )
{
    public int? SourceOffset
    {
        get; init;
    }
    public int? BlockIndex
    {
        get; init;
    }
}

public sealed record DocumentSelection( DocumentLocation Anchor, DocumentLocation Active )
{
    [ System.Text.Json.Serialization.JsonIgnore ]
    public SelectionDirection Direction
    {
        get
        {
            if ( Anchor == null || Active == null || Anchor.Side != Active.Side || Anchor.Path != Active.Path )
                return SelectionDirection.None;
            var comparison = Anchor.SourceOffset is { } a && Active.SourceOffset is { } b ? b.CompareTo( a ):
                Anchor.BlockIndex is { } first && Active.BlockIndex is { } last && first != last ? last.CompareTo( first ):Active.TextOffset.CompareTo( Anchor.TextOffset );
            return comparison < 0 ? SelectionDirection.Backward:comparison > 0 ? SelectionDirection.Forward:SelectionDirection.None;
        }
    }
}
public sealed record ReadingPosition( DocumentLocation Location, double Fraction = 0 );
public sealed class PdfViewState
{
    public bool NightColors
    {
        get; set;
    }
    public double Zoom
    {
        get; set;
    } = 1;
    public bool FitWidth
    {
        get; set;
    } = true;
    public bool FitPage
    {
        get; set;
    }
    public double ViewportX
    {
        get; set;
    }
    public double ViewportY
    {
        get; set;
    }
    public int Page
    {
        get; set;
    } = 1;
}

public sealed class DocumentViewState
{
    public EditorView? Editor
    {
        get; set;
    }
    public int SelectionStart
    {
        get; set;
    }
    public int SelectionEnd
    {
        get; set;
    }
    public double SourceZoom
    {
        get; set;
    } = 1;
    public double SourceFontSize
    {
        get; set;
    } = 13;
    public bool ShowSourceOverview
    {
        get; set;
    }
    public bool SourceWordWrap
    {
        get; set;
    }
    public int SourceIndentationSize
    {
        get; set;
    } = 4;
    public bool SourceTabsToSpaces
    {
        get; set;
    } = true;
    public bool SourceFolding
    {
        get; set;
    }
    public bool SourceIndentationGuides
    {
        get; set;
    }
    public bool SourceMatchBrackets
    {
        get; set;
    } = true;
    public double Zoom
    {
        get; set;
    } = 1;
    public double SplitRatio
    {
        get; set;
    } = .5;
    public DocumentLocation? Position
    {
        get; set;
    }
    public DocumentSelection? Selection
    {
        get; set;
    }
    public ReadingPosition? Reading
    {
        get; set;
    }
    public ReadingPosition? CodeReading
    {
        get; set;
    }
    public ReadingPosition? DesignReading
    {
        get; set;
    }
    public double SourceHorizontalOffset
    {
        get; set;
    }
    public EditorView ActiveSubview
    {
        get; set;
    } = EditorView.Design;
}

/// <summary>Independent axes: changing a renderer must not change mode, scope or content.</summary>
public sealed partial class WorkspaceState
{
    public const int CurrentVersion = 1;
    public int Version
    {
        get; set;
    } = CurrentVersion;
    public WorkMode Mode
    {
        get; set;
    } = WorkMode.Compare;
    public EditorView Editor
    {
        get; set;
    } = EditorView.Design;
    public DocumentFlow Flow
    {
        get; set;
    } = DocumentFlow.Pages;
    public BookViewScope Scope
    {
        get; set;
    } = BookViewScope.CurrentHtml;
    public BookSide ActiveSide
    {
        get; set;
    } = BookSide.Revision;
    public string? ActivePath
    {
        get; set;
    }
    public bool GroupChangesByFile
    {
        get; set;
    }
    public bool ThreeWay
    {
        get; set;
    }
    public bool SyncScrolling
    {
        get; set;
    } = true;
    public bool FollowPdf
    {
        get; set;
    } = true;
    public SyncPanes? SyncGroup
    {
        get; set;
    }
    public SynchronizationMode? SyncMode
    {
        get; set;
    }
    [ System.Text.Json.Serialization.JsonIgnore ]
    public SynchronizationMode EffectiveSyncMode=>SyncMode ?? ( SyncScrolling ? SynchronizationMode.Locked:SynchronizationMode.Manual );
    [ System.Text.Json.Serialization.JsonIgnore ]
    public SyncPanes EffectiveSyncGroup=>SyncGroup ?? ( FollowPdf ? SyncPanes.All:SyncPanes.Books );
    public bool ShowRuler
    {
        get; set;
    }
    public bool DarkPaper
    {
        get; set;
    }
    public bool RibbonCollapsed
    {
        get; set;
    }
    public int RibbonTab
    {
        get; set;
    } = 3;
    public bool PdfFocused
    {
        get; set;
    }
    public bool InspectorPinned
    {
        get; set;
    }
    public bool InspectorHidden
    {
        get; set;
    }
    public bool NavigatorPinned
    {
        get; set;
    }
    public List<double> TwoWayPaneWeights
    {
        get; set;
    } = [ 1, 1 ];
    public List<double> ThreeWayPaneWeights
    {
        get; set;
    } = [ 1, 1, 1 ];
    public IReadOnlyList<double> SourcePaneWeights( int count )=>NormalizePaneWeights( count == 3 ? ThreeWayPaneWeights:count == 2 ? TwoWayPaneWeights:null, count );
    public WorkspaceDockingState? Docking
    {
        get; set;
    }
    public WorkspaceToolLayout? ToolLayout
    {
        get; set;
    }
    public Dictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset> LayoutPresets
    {
        get; set;
    } = [ ];
    public PdfViewState PdfView
    {
        get; set;
    } = new( );
    public Dictionary<BookSide, DocumentPresentation> Presentations
    {
        get; set;
    } = [ ];
    public DocumentPresentation PresentationFor( BookSide side )
    {
        if ( ! Presentations.TryGetValue( side, out var value ) )
        {
            Presentations[ side ] = value = new( );
        }

        return value;
    }
    public Dictionary<BookSide, List<string>> OpenDocuments
    {
        get; set;
    } = [ ];
    public Dictionary<BookSide, string> ActiveResources
    {
        get; set;
    } = [ ];
    public Dictionary<BookSide, string> ReadingResources
    {
        get; set;
    } = [ ];
    public Dictionary<BookSide, string> CodeReadingResources
    {
        get; set;
    } = [ ];
    public Dictionary<BookSide, string> DesignReadingResources
    {
        get; set;
    } = [ ];
    public Dictionary<BookSide, bool> StackedSplits
    {
        get; set;
    } = [ ];
    public Dictionary<BookSide, bool> SplitScrollLinks
    {
        get; set;
    } = [ ];
    public bool IsSplitScrollLinked( BookSide side )=>SplitScrollLinks?.GetValueOrDefault( side, true ) ?? true;
    public Dictionary<string, DocumentViewState> Documents
    {
        get; set;
    } = new( StringComparer.Ordinal );
    public DocumentViewState ViewFor( BookSide side, string path )
    {
        var key = $"{side}:{path}";
        if ( ! Documents.TryGetValue( key, out var view ) )
        {
            Documents[ key ] = view = new( );
        }

        return view;
    }
    public static WorkspaceState ForPreview( string screen )=>new( )
    {
        Mode = screen is "edit" or "split" ? WorkMode.Edit:WorkMode.Compare,
        Editor = screen switch
        {
            "split"=>EditorView.Split,
            "code"=>EditorView.Code,
            _=>EditorView.Design
        },
        Flow = screen is "edit" or "code" or "pdf" ? DocumentFlow.Continuous:DocumentFlow.Pages,
        Scope = screen is "edit" or "code" or "pdf" ? BookViewScope.EntireEpub:BookViewScope.CurrentHtml,
        ThreeWay = screen == "pdf",
        RibbonTab = screen is "edit" or "split" ? 1:3
    };
}
