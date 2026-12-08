namespace Vipl.BookProof.Core;

public sealed partial class WorkspaceState
{
    /// <summary>Copy view preferences against the actual books; stale locations never select unrelated resources.</summary>
    public static WorkspaceState Restore( WorkspaceState? saved, Book? before, Book? after, bool hasPdf )
    {
        var fallbackMode = before is null && after is not null ? WorkMode.Edit : WorkMode.Compare;
        if ( saved?.Version != CurrentVersion )
        {
            saved = null;
        }

        var state = RestoreSettings( saved, after, fallbackMode );
        ReconcileModeAndSide( state, before, after );
        state.Workspace = WorkspaceCatalog.Active( saved?.Workspace, state.Mode );
        state.Surfaces = WorkspaceCatalog.Normalize( saved?.Surfaces );
        state.PdfView = RestorePdfView( saved?.PdfView, hasPdf );
        state.OriginalReferenceHidden &= hasPdf && before is not null;
        var active = state.ActiveSide == BookSide.Original ? before : after;
        if ( active is null || !IsTextResource( active, state.ActivePath ) )
        {
            state.ActivePath = saved?.OpenDocuments.GetValueOrDefault( state.ActiveSide ) is { Count: 0 } ? null : active?.Documents is [ var first, .. ] ? first.Path : null;
        }

        foreach ( var ( side, book ) in new[]
        {
            ( BookSide.Original, before ),
            ( BookSide.Revision, after )
        } )
        {
            state.RestorePanePreferences( saved, side );
            if ( book is null )
                continue;

            state.RestoreSavedDocuments( saved, side, book );
            state.RestoreSelectedResources( saved, side, book );
        }
        if ( state.ActivePath is { } selected )
        {
            var view = state.ViewFor( state.ActiveSide, selected );
            view.Editor = active!.FindDocument( selected ) is not null ? view.Editor ?? state.Editor : EditorView.Code;
            state.Editor = view.Editor.Value;
        }
        state.PdfFocused = saved?.PdfFocused == true && hasPdf && state is { ThreeWay: true, Mode: WorkMode.Compare };
        return state;
    }

    /// <summary>Known saved settings and normalized layouts, with defaults for anything missing or invalid.</summary>
    private static WorkspaceState RestoreSettings( WorkspaceState? saved, Book? after, WorkMode fallbackMode ) => new()
    {
        Mode = Known( saved?.Mode, fallbackMode ),
        Editor = Known( saved?.Editor, EditorView.Design ),
        Flow = Known( saved?.Flow, DocumentFlow.Pages ),
        PageBreaks = Known( saved?.PageBreaks, PageBreakDisplay.Zigzag ),
        Scope = Known( saved?.Scope, BookViewScope.CurrentHtml ),
        ActiveSide = Known( saved?.ActiveSide, after is not null ? BookSide.Revision : BookSide.Original ),
        ActivePath = saved?.ActivePath,
        GroupChangesByFile = saved?.GroupChangesByFile ?? false,
        ThreeWay = saved?.ThreeWay ?? false,
        OriginalReferenceHidden = saved?.OriginalReferenceHidden ?? false,
        SyncScrolling = saved?.SyncScrolling ?? true,
        SmoothSync = saved?.SmoothSync ?? true,
        FollowPdf = saved?.FollowPdf ?? true,
        SyncGroup = saved?.SyncGroup is SyncPanes.Books or ( SyncPanes.Pdf | SyncPanes.Original ) or ( SyncPanes.Pdf | SyncPanes.Revision ) or SyncPanes.All ? saved.SyncGroup : null,
        SyncMode = saved?.SyncMode is { } syncMode && Enum.IsDefined( syncMode ) ? syncMode : null,
        ManualCompletionOnly = saved?.ManualCompletionOnly ?? false,
        ShowRuler = saved?.ShowRuler ?? false,
        ShowBlockBoundaries = saved?.ShowBlockBoundaries ?? false,
        ShowDirectFormatting = saved?.ShowDirectFormatting ?? false,
        ShowOcrDifferences = saved?.ShowOcrDifferences ?? true,
        UniformComparison = UniformComparison.Normalize( saved?.UniformComparison ),
        SkippedChanges = Fingerprints( saved?.SkippedChanges ),
        RestoredChanges = Fingerprints( saved?.RestoredChanges ),
        ShowFormattingMarks = saved?.ShowFormattingMarks ?? false,
        ShowWhitespace = saved?.ShowWhitespace ?? false,
        DarkPaper = saved?.DarkPaper ?? false,
        RibbonCollapsed = saved?.RibbonCollapsed ?? false,
        TypographyCorrections = TypographySettings.Restore( saved?.TypographyCorrections ),
        Proofing = ProofingSettings.Restore( saved?.Proofing ),
        ProofingIgnoreRules = ProofingIgnoreRule.Restore( saved?.ProofingIgnoreRules ),
        ProofingExclusions = ProofingExclusion.Restore( saved?.ProofingExclusions ),
        DisabledProofingRules = ProofingRuleSetting.Restore( saved?.DisabledProofingRules ),
        ProjectDictionary = ProofingTerm.Restore( saved?.ProjectDictionary ),
        PrintProfile = PrintProfileFile.Restore( saved?.PrintProfile ) is { } printProfile ? PrintProfileFile.Serialize( printProfile ) : null,
        TextTransformRules = Readable( saved?.TextTransformRules, text => TransformRuleFile.Serialize( TransformRuleFile.Parse( text ) ) ),
        CssTransformRules = Readable( saved?.CssTransformRules, text => CssTransformRuleFile.Serialize( CssTransformRuleFile.Parse( text ) ) ),
        HtmlTransformRules = Readable( saved?.HtmlTransformRules, text => HtmlTransformRuleFile.Serialize( HtmlTransformRuleFile.Parse( text ) ) ),
        AutomationPlan = Readable( saved?.AutomationPlan, text => AutomationPlanFile.Serialize( AutomationPlanFile.Parse( text ) ) ),
        Bookmarks = BookBookmarks.Restore( saved?.Bookmarks ),
        Annotations = ReadingAnnotations.Restore( saved?.Annotations is { IsDefault: false } annotations ? annotations : null ),
        Ink = ReadingInk.Restore( saved?.Ink is { IsDefault: false } ink ? ink : null ),
        AnnotationDisplay = AnnotationDisplay.Restore( saved?.AnnotationDisplay ),
        DisabledProofingLanguages = ProofingLanguages.Restore( saved?.DisabledProofingLanguages ),
        AutocorrectRules = AutocorrectRule.Restore( saved?.AutocorrectRules ),
        Autocorrect = saved?.Autocorrect ?? new(),
        InspectorPinned = saved?.InspectorPinned ?? false,
        NavigatorPinned = saved?.NavigatorPinned ?? false,
        InspectorHidden = saved?.InspectorHidden ?? false,
        EditingArrangement = saved is not null && Enum.IsDefined( saved.EditingArrangement ) ? saved.EditingArrangement : EditingArrangement.Editing,
        TwoWayPaneWeights = NormalizePaneWeights( saved?.TwoWayPaneWeights, 2 ),
        ThreeWayPaneWeights = NormalizePaneWeights( saved?.ThreeWayPaneWeights, 3 ),
        PrintPreviewPaneWeights = NormalizePaneWeights( saved?.PrintPreviewPaneWeights, 2 ),
        Docking = saved?.Docking is null ? null : WorkspaceDockingState.Normalize( saved.Docking ),
        ToolLayout = saved?.ToolLayout is null ? null : WorkspaceToolLayout.Normalize( saved.ToolLayout ),
        LayoutPresets = WorkspaceLayouts.NormalizePresets( saved?.LayoutPresets ),
        RibbonTab = saved is not null && Enum.IsDefined( saved.RibbonTab ) ? WorkspaceTabs.NormalizeRibbon( saved.RibbonTab ) : WorkspaceTabs.DefaultRibbon( fallbackMode )
    };

    /// <summary>Edit mode needs a revision and opens it; the active side moves to a side that has a book.</summary>
    private static void ReconcileModeAndSide( WorkspaceState state, Book? before, Book? after )
    {
        if ( state.Mode == WorkMode.Edit && after is null )
        {
            state.Mode = WorkMode.Compare;
        }

        if ( state.Mode == WorkMode.Edit && after is not null )
        {
            state.ActiveSide = BookSide.Revision;
        }

        if ( state.ActiveSide == BookSide.Original && before is null )
        {
            state.ActiveSide = BookSide.Revision;
        }

        if ( state.ActiveSide == BookSide.Revision && after is null && before is not null )
        {
            state.ActiveSide = BookSide.Original;
        }
    }

    /// <summary>Night colors need a scan; zoom, fit and viewport are normalized and fitting the page excludes fitting the width.</summary>
    private static PdfViewState RestorePdfView( PdfViewState? pdf, bool hasPdf ) => new()
    {
        NightColors = hasPdf && ( pdf?.NightColors ?? false ),
        Continuous = pdf?.Continuous ?? false,
        Zoom = PdfViewState.NormalizeZoom( pdf?.Zoom ?? PdfViewState.DefaultZoom ),
        FitWidth = pdf?.FitPage != true && ( pdf?.FitWidth ?? true ),
        FitPage = pdf?.FitPage ?? false,
        ViewportX = Finite( pdf?.ViewportX ?? 0, 0, 1, 0 ),
        ViewportY = Finite( pdf?.ViewportY ?? 0, 0, 1, 0 ),
        Page = Math.Max( 1, pdf?.Page ?? 1 )
    };

    private void RestorePanePreferences( WorkspaceState? saved, BookSide side )
    {
        Presentations[ side ] = DocumentPresentation.Normalize( saved?.Presentations.GetValueOrDefault( side ) );
        if ( saved?.StackedSplits.TryGetValue( side, out var stacked ) == true )
        {
            StackedSplits[ side ] = stacked;
        }
        if ( saved?.SplitScrollLinks.TryGetValue( side, out var linked ) == true )
        {
            SplitScrollLinks[ side ] = linked;
        }
    }

    private void RestoreSavedDocuments( WorkspaceState? saved, BookSide side, Book book )
    {
        var prefix = side + ":";
        foreach ( var pair in saved?.Documents ?? [] )
        {
            if ( !pair.Key.StartsWith( prefix, StringComparison.Ordinal ) || pair.Value is null )
                continue;
            var path = pair.Key[ prefix.Length .. ];
            if ( !IsTextResource( book, path ) )
                continue;
            Documents[ pair.Key ] = RestoreDocumentView( pair.Value, side, book, path );
        }
    }

    private void RestoreSelectedResources( WorkspaceState? saved, BookSide side, Book book )
    {
        if ( saved?.ActiveResources.TryGetValue( side, out var path ) == true && IsTextResource( book, path ) )
        {
            ActiveResources[ side ] = path;
        }

        if ( saved?.ReadingResources.TryGetValue( side, out var readingPath ) == true && IsTextResource( book, readingPath ) && ViewFor( side, readingPath ).Reading is not null )
        {
            ReadingResources[ side ] = readingPath;
        }

        if ( saved?.CodeReadingResources.TryGetValue( side, out var codePath ) == true && IsTextResource( book, codePath ) && ViewFor( side, codePath ).CodeReading is not null )
        {
            CodeReadingResources[ side ] = codePath;
        }

        if ( saved?.DesignReadingResources.TryGetValue( side, out var designPath ) == true && book.FindDocument( designPath ) is not null && ViewFor( side, designPath ).DesignReading is not null )
        {
            DesignReadingResources[ side ] = designPath;
        }

        OpenDocuments[ side ] = saved?.OpenDocuments.GetValueOrDefault( side )?.ToList() ?? [ .. book.Documents.Select( document => document.Path ) ];
        PinnedDocuments[ side ] = saved?.PinnedDocuments.GetValueOrDefault( side )?.OfType<string>().ToList() ?? [];
        ResourceFor( side, book );
        var open = OpenDocumentPathsFor( side, book );
        // A split survives only for a document that is still open, once, with an orientation this version knows; the one split of
        // a project saved before several documents could be split is read the same way (#623).
        IEnumerable<DocumentSplitView?> splits = [ .. saved?.DocumentSplits ?? [], saved?.DocumentSplit ];
        foreach ( var split in splits.OfType<DocumentSplitView>() )
        {
            if ( split.Side == side && split.Path is { } splitPath && open.Contains( splitPath, StringComparer.Ordinal ) && Enum.IsDefined( split.Orientation )
                && SplitOf( side, splitPath ) is null )
            {
                // A second view this version cannot show is shown as Code.
                DocumentSplits.Add( split.View is EditorView.Code or EditorView.Design ? split : split with
                {
                    View = EditorView.Code
                } );
            }
        }

        if ( saved?.FloatingDocument is { } floating && floating.Side == side && floating.Path is { } floatingPath && open.Contains( floatingPath, StringComparer.Ordinal ) )
        {
            FloatingDocument = floating with
            {
                Bounds = floating.Bounds is null ? null : WorkspaceDockingState.NormalizeBounds( floating.Bounds )
            };
        }
    }

    private static DocumentViewState RestoreDocumentView( DocumentViewState view, BookSide side, Book book, string path )
    {
        var document = book.FindDocument( path );
        var source = document?.Serialize() ?? Book.Decode( book.Resources[ path ] );
        var blocks = document is null ? [] : DesignDocument.GetBlocks( document.Dom );
        var restore = new DocumentViewRestore( side, path, source, document, blocks );
        var position = restore.Location( view.Position );
        var selection = restore.Selection( view, position );
        return new()
        {
            Editor = view.Editor is { } editor && Enum.IsDefined( editor ) ? editor : null,
            SelectionStart = selection.Start,
            SelectionEnd = selection.End,
            Selection = selection.Value,
            Reading = restore.Reading( view.Reading ),
            CodeReading = restore.Reading( view.CodeReading ),
            DesignReading = restore.Reading( view.DesignReading ),
            SourceHorizontalOffset = Finite( view.SourceHorizontalOffset, 0, 1e9, 0 ),
            ActiveSubview = view.ActiveSubview == EditorView.Code ? EditorView.Code : EditorView.Design,
            SourceZoom = DocumentViewState.NormalizeZoom( view.SourceZoom ),
            SourceFontSize = DocumentViewState.NormalizeFontSize( view.SourceFontSize ),
            ShowSourceOverview = view.ShowSourceOverview,
            SourceWordWrap = view.SourceWordWrap,
            SourceFormat = view.SourceFormat?.Normalize(),
            SourceIndentationSize = DocumentViewState.NormalizeIndentation( view.SourceIndentationSize ),
            SourceTabsToSpaces = view.SourceTabsToSpaces,
            SourceFolding = view.SourceFolding,
            SourceIndentationGuides = view.SourceIndentationGuides,
            SourceMatchBrackets = view.SourceMatchBrackets,
            Zoom = DocumentViewState.NormalizeZoom( view.Zoom ),
            SplitRatio = DocumentViewState.NormalizeSplit( view.SplitRatio ),
            Position = position
        };
    }

    private static T Known<T>( T? value, T fallback ) where T : struct, Enum => value is { } present && Enum.IsDefined( present ) ? present : fallback;

    private static double Finite( double value, double min, double max, double fallback ) => double.IsFinite( value ) ? Math.Clamp( value, min, max ) : fallback;

    private static List<double> NormalizePaneWeights( IReadOnlyList<double>? values, int count )
    {
        if ( count < 1 )
            return [];
        if ( values?.Count != count || values.Any( v => !double.IsFinite( v ) || v <= 0 || v > 1e6 ) )
            return [ .. Enumerable.Repeat( 1d / count, count ) ];
        var total = values.Sum();
        return [ .. values.Select( v => v / total ) ];
    }

    /// <summary>A saved file kept with the project as the stable text it reads back to, or null when it is missing or unusable.</summary>
    private static string? Readable( string? saved, Func<string, string> reread )
    {
        if ( saved is null )
            return null;
        try
        {
            return reread( saved );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    private static List<string> Fingerprints( IEnumerable<string>? saved ) => [ .. ( saved ?? [] ).Where( fingerprint => !string.IsNullOrEmpty( fingerprint ) ).Distinct( StringComparer.Ordinal ) ];
}
