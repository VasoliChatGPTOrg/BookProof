using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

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

/// <summary>How the book's own printed page markers are drawn in the Design flow: a zigzag line, a plain line or not at all.</summary>
public enum PageBreakDisplay
{
    Zigzag, Line, Hidden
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
    public int? SourceOffset { get; init; }
    public int? BlockIndex { get; init; }
}

public sealed record DocumentSelection( DocumentLocation Anchor, DocumentLocation Active )
{
    [ JsonIgnore ]
    public SelectionDirection Direction
    {
        get
        {
            if ( Anchor.Side != Active.Side || Anchor.Path != Active.Path )
                return SelectionDirection.None;
            var comparison = Anchor.SourceOffset is { } a && Active.SourceOffset is { } b ? b.CompareTo( a ) :
                Anchor.BlockIndex is { } first && Active.BlockIndex is { } last && first != last ? last.CompareTo( first ) : Active.TextOffset.CompareTo( Anchor.TextOffset );
            return comparison < 0 ? SelectionDirection.Backward : comparison > 0 ? SelectionDirection.Forward : SelectionDirection.None;
        }
    }
}

public sealed record ReadingPosition( DocumentLocation Location, double Fraction = 0 );

public sealed class PdfViewState
{
    public const double MinimumZoom = .1;
    public const double MaximumZoom = 4;
    public const double DefaultZoom = 1;

    public static double NormalizeZoom( double zoom ) => double.IsFinite( zoom ) ? Math.Clamp( zoom, MinimumZoom, MaximumZoom ) : DefaultZoom;

    public bool NightColors { get; set; }

    /// <summary>Shows every page in one scrolling column instead of one page at a time.</summary>
    public bool Continuous { get; set; }
    public double Zoom { get; set; } = DefaultZoom;
    public bool FitWidth { get; set; } = true;
    public bool FitPage { get; set; }
    public double ViewportX { get; set; }
    public double ViewportY { get; set; }
    public int Page { get; set; } = 1;
}

public sealed class DocumentViewState
{
    public const int MinimumFontSize = 8;
    public const int MaximumFontSize = 72;
    public const int DefaultFontSize = 13;
    public const int MinimumIndentation = 2;
    public const int MaximumIndentation = 8;
    public const int DefaultIndentation = 4;
    public const double MinimumSplitRatio = .15;
    private const double MaximumSplitRatio = .85;
    public const double BalancedSplitRatio = .5;
    public const double MinimumZoom = .1;
    public const double MaximumZoom = 5;
    public const double DefaultZoom = 1;
    public const int PercentScale = 100;

    public static double NormalizeSplit( double ratio )
        => double.IsFinite( ratio ) ? Math.Clamp( ratio, MinimumSplitRatio, MaximumSplitRatio ) : BalancedSplitRatio;

    public static double NormalizeZoom( double zoom ) => double.IsFinite( zoom ) ? Math.Clamp( zoom, MinimumZoom, MaximumZoom ) : DefaultZoom;

    public static double NormalizeFontSize( double size ) => double.IsFinite( size ) ? Math.Clamp( size, MinimumFontSize, MaximumFontSize ) : DefaultFontSize;

    public static int NormalizeIndentation( int size ) => Math.Clamp( size, MinimumIndentation, MaximumIndentation );

    public EditorView? Editor { get; set; }
    public int SelectionStart { get; set; }
    public int SelectionEnd { get; set; }
    public double SourceZoom { get; set; } = DefaultZoom;
    public double SourceFontSize { get; set; } = DefaultFontSize;
    public bool ShowSourceOverview { get; set; }
    public bool SourceWordWrap { get; set; }
    public SourceLineFormat? SourceFormat { get; set; }
    public int SourceIndentationSize { get; set; } = DefaultIndentation;
    public bool SourceTabsToSpaces { get; set; } = true;
    public bool SourceFolding { get; set; }
    public bool SourceIndentationGuides { get; set; }
    public bool SourceMatchBrackets { get; set; } = true;
    public double Zoom { get; set; } = DefaultZoom;
    public double SplitRatio { get; set; } = BalancedSplitRatio;
    public DocumentLocation? Position { get; set; }
    public DocumentSelection? Selection { get; set; }
    public ReadingPosition? Reading { get; set; }
    public ReadingPosition? CodeReading { get; set; }
    public ReadingPosition? DesignReading { get; set; }
    public double SourceHorizontalOffset { get; set; }
    public EditorView ActiveSubview { get; set; } = EditorView.Design;
}

/// <summary>Independent axes: changing a renderer must not change mode, scope or content.</summary>
public sealed partial class WorkspaceState
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public WorkMode Mode { get; set; } = WorkMode.Compare;

    /// <summary>The open workspace; projects saved before workspaces existed leave it empty and their work mode names it.</summary>
    public WorkspaceKind? Workspace { get; set; }

    [ JsonIgnore ]
    public WorkspaceKind ActiveWorkspace => WorkspaceCatalog.Active( Workspace, Mode );

    /// <summary>What each workspace last showed, kept while another workspace is open.</summary>
    public Dictionary<WorkspaceKind, WorkspaceSurfaceState> Surfaces { get; set; } = [];
    public EditorView Editor { get; set; } = EditorView.Design;
    public DocumentFlow Flow { get; set; } = DocumentFlow.Pages;
    public PageBreakDisplay PageBreaks { get; set; } = PageBreakDisplay.Zigzag;
    public BookViewScope Scope { get; set; } = BookViewScope.CurrentHtml;
    public BookSide ActiveSide { get; set; } = BookSide.Revision;
    public string? ActivePath { get; set; }
    public bool GroupChangesByFile { get; set; }
    public bool ThreeWay { get; set; }

    /// <summary>The original stays attached and compared but its pane is out of view; the scan is then the visible reference.</summary>
    public bool OriginalReferenceHidden { get; set; }

    /// <summary>A comparison always shows a reference: the original can only be out of view while the scan is shown.</summary>
    [ JsonIgnore ]
    public bool OriginalPaneShown => !( OriginalReferenceHidden && ThreeWay );

    public bool SyncScrolling { get; set; } = true;

    /// <summary>Synchronized followers glide to their targets instead of jumping; off shows the target at once.</summary>
    public bool SmoothSync { get; set; } = true;
    public bool FollowPdf { get; set; } = true;
    public SyncPanes? SyncGroup { get; set; }
    public SynchronizationMode? SyncMode { get; set; }

    [ JsonIgnore ]
    public SynchronizationMode EffectiveSyncMode => SyncMode ?? ( SyncScrolling ? SynchronizationMode.Locked : SynchronizationMode.Manual );

    [ JsonIgnore ]
    public SyncPanes EffectiveSyncGroup => SyncGroup ?? ( FollowPdf ? SyncPanes.All : SyncPanes.Books );

    /// <summary>True when source completion is offered only on request, never while typing.</summary>
    public bool ManualCompletionOnly { get; set; }

    public bool ShowRuler { get; set; }
    public bool ShowBlockBoundaries { get; set; }

    /// <summary>Design marks text with direct formatting apart from text that only inherits named styles.</summary>
    public bool ShowDirectFormatting { get; set; }

    /// <summary>Design marks the comparison's differences, the OCR evidence, in the compared books; off leaves plain text.</summary>
    public bool ShowOcrDifferences { get; set; } = true;
    public UniformComparison UniformComparison { get; set; } = new();

    /// <summary>Fingerprints of the differences the reviewer skipped; skipping leaves the books and the reviewed decisions as they are.</summary>
    public List<string> SkippedChanges { get; init; } = [];

    /// <summary>Fingerprints of the differences restored to the original text, which therefore left the queue.</summary>
    public List<string> RestoredChanges { get; init; } = [];

    public bool ShowFormattingMarks { get; set; }
    public bool ShowWhitespace { get; set; }
    public bool DarkPaper { get; set; }
    public bool RibbonCollapsed { get; set; }
    public StudioRibbonTab RibbonTab { get; set; } = StudioRibbonTab.Compare;
    public TypographyOptions TypographyCorrections { get; set; } = new();
    public ProofingSettings Proofing { get; set; } = new();
    [ JsonConverter( typeof( SavedEntryList<ProofingIgnoreRule> ) ) ]
    public List<ProofingIgnoreRule> ProofingIgnoreRules { get; init; } = [];

    [ JsonConverter( typeof( SavedEntryList<ProofingExclusion> ) ) ]
    public List<ProofingExclusion> ProofingExclusions { get; set; } = [];

    [ JsonConverter( typeof( SavedEntryList<ProofingRuleSetting> ) ) ]
    public List<ProofingRuleSetting> DisabledProofingRules { get; set; } = [];
    public List<ProofingTerm> ProjectDictionary { get; set; } = [];

    /// <summary>The project's print profile as a profile file, or null while the project states no print setting.</summary>
    public string? PrintProfile { get; set; }

    /// <summary>The project's text transform rules as a rules file (#585), or null while it keeps none.</summary>
    public string? TextTransformRules { get; set; }

    /// <summary>The project's CSS transform rules as a rules file (#585), or null while it keeps none.</summary>
    public string? CssTransformRules { get; set; }

    /// <summary>The project's HTML transform rules as a rules file (#585), or null while it keeps none.</summary>
    public string? HtmlTransformRules { get; set; }

    /// <summary>The project's automation plan as a plan file (#598), or null while it keeps none.</summary>
    public string? AutomationPlan { get; set; }

    /// <summary>The project's bookmarks in the order they were added; they follow renamed resources.</summary>
    [ JsonConverter( typeof( SavedEntryList<BookBookmark> ) ) ]
    public List<BookBookmark> Bookmarks { get; init; } = [];

    /// <summary>The reader's annotations; changing them goes through <see cref="EditingSession.ChangeAnnotations"/> so Undo restores them.</summary>
    [ JsonConverter( typeof( SavedEntryImmutableArray<ReadingAnnotation> ) ) ]
    public ImmutableArray<ReadingAnnotation> Annotations { get; set; } = [];

    /// <summary>The reader's ink strokes in the order they were drawn; changing them goes through <see cref="EditingSession.ChangeInk"/> so Undo restores them.</summary>
    [ JsonConverter( typeof( SavedEntryImmutableArray<InkStroke> ) ) ]
    public ImmutableArray<InkStroke> Ink { get; set; } = [];

    public AnnotationDisplay AnnotationDisplay { get; set; } = new();

    public List<string> DisabledProofingLanguages { get; set; } = [];
    public List<AutocorrectRule> AutocorrectRules { get; set; } = [];
    public AutocorrectOptions Autocorrect { get; set; } = new();
    public bool PdfFocused { get; set; }
    public bool InspectorPinned { get; set; }
    public bool InspectorHidden { get; set; }

    /// <summary>Whether Compare shows the revision before the original. Only the order changes; each pane keeps its role.</summary>
    public bool TextPanesSwapped { get; set; }

    /// <summary>Which arrangement of the editing workspace is in use, so a reopened project names it again.</summary>
    public EditingArrangement EditingArrangement { get; set; }
    public bool NavigatorPinned { get; set; }
    public List<double> TwoWayPaneWeights { get; set; } = [ 1, 1 ];
    public List<double> ThreeWayPaneWeights { get; set; } = [ 1, 1, 1 ];

    public IReadOnlyList<double> SourcePaneWeights( int count ) => NormalizePaneWeights( count switch
    {
        3 => ThreeWayPaneWeights,
        2 => TwoWayPaneWeights,
        _ => null
    }, count );

    /// <summary>
    /// The widths of the Revision and the print preview beside it in the Print workspace (#591), kept apart from the two
    /// book sides of Compare, so that resizing one workspace leaves the other as it was.
    /// </summary>
    public List<double> PrintPreviewPaneWeights { get; set; } = [ 1, 1 ];

    public IReadOnlyList<double> PrintPreviewWeights() => NormalizePaneWeights( PrintPreviewPaneWeights, 2 );

    public WorkspaceDockingState? Docking { get; set; }
    public WorkspaceToolLayout? ToolLayout { get; set; }
    public Dictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset> LayoutPresets { get; set; } = [];
    public PdfViewState PdfView { get; set; } = new();
    public Dictionary<BookSide, DocumentPresentation> Presentations { get; init; } = [];

    public DocumentPresentation PresentationFor( BookSide side )
    {
        if ( !Presentations.TryGetValue( side, out var value ) )
        {
            Presentations[ side ] = value = new();
        }

        return value;
    }

    public Dictionary<BookSide, List<string>> OpenDocuments { get; init; } = [];

    /// <summary>Open documents pinned to the start of their strip, per source, in the order they were pinned.</summary>
    public Dictionary<BookSide, List<string>> PinnedDocuments { get; init; } = [];

    /// <summary>
    /// The open documents each shown in a second Code view beside or below its first, which shares its draft and history (#578,
    /// #583); any number of open documents may be split, each at most once (#623).
    /// </summary>
    [ JsonConverter( typeof( SavedEntryList<DocumentSplitView> ) ) ]
    public List<DocumentSplitView> DocumentSplits { get; init; } = [];

    /// <summary>The one split a project saved before several documents could be split; it is read into <see cref="DocumentSplits"/> and not written.</summary>
    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public DocumentSplitView? DocumentSplit { get; set; }

    /// <summary>The split of an open document, or null when it is not split.</summary>
    public DocumentSplitView? SplitOf( BookSide side, string path ) => DocumentSplits.FirstOrDefault( split => split.Side == side && split.Path == path );

    /// <summary>Splits a document in the orientation, replacing its earlier split.</summary>
    public void Split( BookSide side, string path, DocumentSplitOrientation orientation )
    {
        Unsplit( side, path );
        DocumentSplits.Add( new( side, path, orientation ) );
    }

    /// <summary>Shows the split document's second view as Code or Design; a split it does not have, or another view, changes nothing.</summary>
    public bool ShowSecondView( BookSide side, string path, EditorView view )
    {
        if ( view is not ( EditorView.Code or EditorView.Design ) || SplitOf( side, path ) is not { } split || split.View == view )
            return false;
        DocumentSplits[ DocumentSplits.IndexOf( split ) ] = split with
        {
            View = view
        };
        return true;
    }

    /// <summary>Ends the split of a document, if it is split.</summary>
    public bool Unsplit( BookSide side, string path ) => DocumentSplits.RemoveAll( split => split.Side == side && split.Path == path ) > 0;

    /// <summary>The open document shown in its own window instead of the document pane, with that window's bounds (#579).</summary>
    public FloatingDocumentView? FloatingDocument { get; set; }
    public Dictionary<BookSide, string> ActiveResources { get; init; } = [];
    public Dictionary<BookSide, string> ReadingResources { get; init; } = [];
    public Dictionary<BookSide, string> CodeReadingResources { get; init; } = [];
    public Dictionary<BookSide, string> DesignReadingResources { get; init; } = [];
    public Dictionary<BookSide, bool> StackedSplits { get; init; } = [];
    public Dictionary<BookSide, bool> SplitScrollLinks { get; init; } = [];

    public bool IsSplitScrollLinked( BookSide side ) => SplitScrollLinks.GetValueOrDefault( side, true );

    public Dictionary<string, DocumentViewState> Documents { get; init; } = new( StringComparer.Ordinal );

    public DocumentViewState ViewFor( BookSide side, string path )
    {
        var key = ViewKey( side, path );
        if ( !Documents.TryGetValue( key, out var view ) )
        {
            Documents[ key ] = view = new();
        }

        return view;
    }

    public static WorkMode PreviewMode( string screen ) => screen is "edit" or "split" ? WorkMode.Edit : WorkMode.Compare;

    public static WorkspaceState ForPreview( string screen ) => new()
    {
        Mode = PreviewMode( screen ),
        Editor = screen switch
        {
            "split" => EditorView.Split,
            "code" => EditorView.Code,
            _ => EditorView.Design
        },
        Flow = screen is "edit" or "code" or "pdf" ? DocumentFlow.Continuous : DocumentFlow.Pages,
        Scope = screen is "edit" or "code" or "pdf" ? BookViewScope.EntireEpub : BookViewScope.CurrentHtml,
        ThreeWay = screen == "pdf",
        RibbonTab = WorkspaceTabs.DefaultRibbon( PreviewMode( screen ) )
    };
}

/// <summary>Where the second view of a split document stands: to the right of its first view or below it.</summary>
public enum DocumentSplitOrientation
{
    Right, Down
}

/// <summary>A document shown in two views of the same draft, and where the second view stands.</summary>
public sealed record DocumentSplitView( BookSide Side, string Path, DocumentSplitOrientation Orientation )
{
    /// <summary>What the second view shows (#623): the editable Code view, or a Design view of the same draft that follows it.</summary>
    public EditorView View { get; init; } = EditorView.Code;
}

/// <summary>A document floated into its own window, and where that window stood when it last moved.</summary>
public sealed record FloatingDocumentView( BookSide Side, string Path )
{
    public FloatingToolBounds? Bounds { get; init; }
}
