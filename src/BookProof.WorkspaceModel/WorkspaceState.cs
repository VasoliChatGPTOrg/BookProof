using System.Text.Json.Serialization;

namespace Vipl.BookProof.WorkspaceModel;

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

[ Flags ]
public enum SyncPanes
{
    Original = 1, Revision = 2, Pdf = 4, Books = Original | Revision, All = Books | Pdf
}

public enum SynchronizationMode
{
    Locked, Manual
}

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

    /// <summary>The state for another view of the document, which starts with the caret and the place of this one.</summary>
    internal DocumentViewState Copy() => ( DocumentViewState ) MemberwiseClone();

    /// <summary>The caret, the selection and the places go on in the document under its new name.</summary>
    internal void Rename( string from, string to )
    {
        Position = Position is null ? null : Renamed( Position );
        Selection = Selection is null ? null : new( Renamed( Selection.Anchor ), Renamed( Selection.Active ) );
        ( Reading, CodeReading, DesignReading ) = ( Read( Reading ), Read( CodeReading ), Read( DesignReading ) );
        return;

        DocumentLocation Renamed( DocumentLocation place ) => place.Path == from ? place with
        {
            Path = to
        } : place;

        ReadingPosition? Read( ReadingPosition? reading ) => reading is null ? null : reading with
        {
            Location = Renamed( reading.Location )
        };
    }

    /// <summary>Goes on with the caret, the selection and the line on the screen of a view that showed the document's Code.</summary>
    internal void GoOnWith( DocumentViewState code )
    {
        ( SelectionStart, SelectionEnd, Selection, Position ) = ( code.SelectionStart, code.SelectionEnd, code.Selection, code.Position );
        ( CodeReading, SourceHorizontalOffset ) = ( code.CodeReading, code.SourceHorizontalOffset );
        // Code counts the share of a line above the screen and Design the share of a paragraph, so the pane begins with the whole line.
        Reading = DesignReading = code.CodeReading is { } place ? place with
        {
            Fraction = 0
        } : code.Reading;
        if ( Editor == EditorView.Split )
        {
            ActiveSubview = EditorView.Code;
        }
    }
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

    /// <summary>True when the commands over selected text are turned off (#748).</summary>
    public bool HideSelectionToolbar { get; set; }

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

    /// <summary>The reader's annotations; changing them goes through the editing session so Undo restores them.</summary>
    [ JsonConverter( typeof( SavedEntryImmutableArray<ReadingAnnotation> ) ) ]
    public ImmutableArray<ReadingAnnotation> Annotations { get; set; } = [];

    /// <summary>The reader's ink strokes in the order they were drawn; changing them goes through the editing session so Undo restores them.</summary>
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
    /// The open documents each shown in a second view beside or below its first, which shares its draft and history (#578,
    /// #583); any number of open documents may be split, each at most once (#623).
    /// </summary>
    [ JsonConverter( typeof( SavedEntryList<DocumentSplitView> ) ) ]
    public List<DocumentSplitView> DocumentSplits { get; init; } = [];

    /// <summary>The one split a project saved before several documents could be split; it is read into <see cref="DocumentSplits"/> and not written.</summary>
    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public DocumentSplitView? DocumentSplit { get; set; }

    /// <summary>The split of an open document, or null when it is not split.</summary>
    public DocumentSplitView? SplitOf( BookSide side, string path ) => DocumentSplits.FirstOrDefault( split => split.Side == side && split.Path == path );

    /// <summary>
    /// Splits a document in the orientation. A document that is split already has its second view moved there, which otherwise stays as it is. A new second view starts where the first one stands (#623).
    /// </summary>
    public void Split( BookSide side, string path, DocumentSplitOrientation orientation )
    {
        var moved = Change( side, path, split => split with
        {
            Orientation = orientation
        } );
        if ( !moved )
        {
            DocumentSplits.Add( new( side, path, orientation )
            {
                Second = ViewFor( side, path ).Copy()
            } );
        }
    }

    /// <summary>Shows the split document's second view as Code, Design or both; a split it does not have, or the view it shows, changes nothing.</summary>
    public bool ShowSecondView( BookSide side, string path, EditorView view ) => Enum.IsDefined( view ) && SplitOf( side, path )?.View != view && Change( side,
        path,
        split => split with
        {
            View = view
        } );

    /// <summary>Remembers how a split document's pane is divided between its two views.</summary>
    public void DivideSplit( BookSide side, string path, double ratio ) => Change( side,
        path,
        split => split with
        {
            Ratio = DocumentViewState.NormalizeSplit( ratio )
        } );

    private bool Change( BookSide side, string path, Func<DocumentSplitView, DocumentSplitView> change )
    {
        if ( SplitOf( side, path ) is not { } split )
            return false;
        DocumentSplits[ DocumentSplits.IndexOf( split ) ] = change( split );
        return true;
    }

    /// <summary>Ends the split of a document, if it is split.</summary>
    public bool Unsplit( BookSide side, string path ) => DocumentSplits.RemoveAll( split => split.Side == side && split.Path == path ) > 0;

    /// <summary>The open document shown in its own window instead of the document pane, with that window's bounds (#579).</summary>
    public FloatingDocumentView? FloatingDocument { get; set; }

    /// <summary>Where the window of the last floating document stood, so that the next one opens there (#623).</summary>
    public FloatingToolBounds? FloatingDocumentBounds { get; set; }

    /// <summary>
    /// Shows a document in its own window, which starts with the caret and the place of the pane and opens where the last such window stood. The document that floated until now returns to
    /// the pane.
    /// </summary>
    public void Float( BookSide side, string path )
    {
        Redock();
        Unsplit( side, path );
        FloatingDocument = new( side, path )
        {
            Bounds = FloatingDocumentBounds,
            View = ViewFor( side, path ).Copy()
        };
    }

    /// <summary>Returns the floating document to the pane, which goes on where its window was left.</summary>
    public void Redock()
    {
        if ( FloatingDocument is not { } floating )
            return;
        ViewFor( floating.Side, floating.Path ).GoOnWith( floating.View );
        foreach ( var resources in new[] { ReadingResources, CodeReadingResources, DesignReadingResources } )
        {
            resources[ floating.Side ] = floating.Path;
        }

        FloatingDocumentBounds = floating.Bounds;
        FloatingDocument = null;
    }

    // Where the reader works is a matter of the moment. A project that is opened again begins in its pane.
    private DocumentViewState? _beside;

    /// <summary>
    /// The Code view of a document beside its pane in which the reader works (#623): the second view of a split, or the window of a floating document, once it had the keyboard last. None
    /// while the reader works in the pane.
    /// </summary>
    public DocumentViewState? ViewBeside( BookSide side, string path )
    {
        var beside = FloatingDocument is { } floating && ( floating.Side, floating.Path ) == ( side, path ) ? floating.View :
            SplitOf( side, path ) is { View: not EditorView.Design } split ? split.Second : null;
        return Mode == WorkMode.Edit && beside is not null && ReferenceEquals( beside, _beside ) ? beside : null;
    }

    /// <summary>The view of a document in which the reader works, whose caret and selection the commands act on.</summary>
    public DocumentViewState ViewInUse( BookSide side, string path ) => ViewBeside( side, path ) ?? ViewFor( side, path );

    /// <summary>The reader goes on in a view beside the pane, or in the pane when there is none.</summary>
    public void WorkIn( DocumentViewState? beside ) => _beside = beside;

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
    /// <summary>What the second view shows (#623): the editable Code view, a Design view of the same draft that follows it, or both.</summary>
    public EditorView View { get; init; } = EditorView.Code;

    /// <summary>The share of the pane that the first view takes.</summary>
    public double Ratio { get; init; } = DocumentViewState.BalancedSplitRatio;

    /// <summary>The caret, the selection and the place of the second view, and how it is divided between Code and Design.</summary>
    public DocumentViewState Second { get; init; } = new();
}

/// <summary>A document floated into its own window, and where that window stood when it last moved.</summary>
public sealed record FloatingDocumentView( BookSide Side, string Path )
{
    public FloatingToolBounds? Bounds { get; init; }

    /// <summary>The caret, the selection and the place of the window's view.</summary>
    public DocumentViewState View { get; init; } = new();
}
