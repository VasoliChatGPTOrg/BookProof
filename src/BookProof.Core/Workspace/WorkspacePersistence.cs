using AngleSharp.Dom;

namespace BookProof.Core;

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
        state.PdfView = RestorePdfView( saved?.PdfView, hasPdf );
        var active = state.ActiveSide == BookSide.Original ? before : after;
        if ( active is null || !IsTextResource( active, state.ActivePath ) )
        {
            state.ActivePath = saved?.OpenDocuments?.GetValueOrDefault( state.ActiveSide ) is { Count: 0 } ? null : active?.Documents.FirstOrDefault()?.Path;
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
        state.PdfFocused = saved?.PdfFocused == true && hasPdf && state.ThreeWay && state.Mode == WorkMode.Compare;
        return state;
    }

    /// <summary>Known saved settings and normalized layouts, with defaults for anything missing or invalid.</summary>
    private static WorkspaceState RestoreSettings( WorkspaceState? saved, Book? after, WorkMode fallbackMode ) => new()
    {
        Mode = Known( saved?.Mode, fallbackMode ),
        Editor = Known( saved?.Editor, EditorView.Design ),
        Flow = Known( saved?.Flow, DocumentFlow.Pages ),
        Scope = Known( saved?.Scope, BookViewScope.CurrentHtml ),
        ActiveSide = Known( saved?.ActiveSide, after is not null ? BookSide.Revision : BookSide.Original ),
        ActivePath = saved?.ActivePath,
        GroupChangesByFile = saved?.GroupChangesByFile ?? false,
        ThreeWay = saved?.ThreeWay ?? false,
        SyncScrolling = saved?.SyncScrolling ?? true,
        FollowPdf = saved?.FollowPdf ?? true,
        SyncGroup = saved?.SyncGroup is SyncPanes.Books or ( SyncPanes.Pdf | SyncPanes.Original ) or ( SyncPanes.Pdf | SyncPanes.Revision ) or SyncPanes.All ? saved.SyncGroup : null,
        SyncMode = saved?.SyncMode is { } syncMode && Enum.IsDefined( syncMode ) ? syncMode : null,
        ShowRuler = saved?.ShowRuler ?? false,
        ShowFormattingMarks = saved?.ShowFormattingMarks ?? false,
        ShowWhitespace = saved?.ShowWhitespace ?? false,
        DarkPaper = saved?.DarkPaper ?? false,
        RibbonCollapsed = saved?.RibbonCollapsed ?? false,
        TypographyCorrections = TypographySettings.Restore( saved?.TypographyCorrections ),
        InspectorPinned = saved?.InspectorPinned ?? false,
        NavigatorPinned = saved?.NavigatorPinned ?? false,
        InspectorHidden = saved?.InspectorHidden ?? false,
        TwoWayPaneWeights = NormalizePaneWeights( saved?.TwoWayPaneWeights, 2 ),
        ThreeWayPaneWeights = NormalizePaneWeights( saved?.ThreeWayPaneWeights, 3 ),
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
        Zoom = PdfViewState.NormalizeZoom( pdf?.Zoom ?? PdfViewState.DefaultZoom ),
        FitWidth = pdf?.FitPage != true && ( pdf?.FitWidth ?? true ),
        FitPage = pdf?.FitPage ?? false,
        ViewportX = Finite( pdf?.ViewportX ?? 0, 0, 1, 0 ),
        ViewportY = Finite( pdf?.ViewportY ?? 0, 0, 1, 0 ),
        Page = Math.Max( 1, pdf?.Page ?? 1 )
    };

    private void RestorePanePreferences( WorkspaceState? saved, BookSide side )
    {
        Presentations[ side ] = DocumentPresentation.Normalize( saved?.Presentations?.GetValueOrDefault( side ) );
        if ( saved?.StackedSplits?.TryGetValue( side, out var stacked ) == true )
        {
            StackedSplits[ side ] = stacked;
        }
        if ( saved?.SplitScrollLinks?.TryGetValue( side, out var linked ) == true )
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
        if ( saved?.ActiveResources?.TryGetValue( side, out var path ) == true && IsTextResource( book, path ) )
        {
            ActiveResources[ side ] = path;
        }

        if ( saved?.ReadingResources?.TryGetValue( side, out var readingPath ) == true && IsTextResource( book, readingPath ) && ViewFor( side, readingPath ).Reading is not null )
        {
            ReadingResources[ side ] = readingPath;
        }

        if ( saved?.CodeReadingResources?.TryGetValue( side, out var codePath ) == true && IsTextResource( book, codePath ) && ViewFor( side, codePath ).CodeReading is not null )
        {
            CodeReadingResources[ side ] = codePath;
        }

        if ( saved?.DesignReadingResources?.TryGetValue( side, out var designPath ) == true && book.FindDocument( designPath ) is not null && ViewFor( side, designPath ).DesignReading is not null )
        {
            DesignReadingResources[ side ] = designPath;
        }

        OpenDocuments[ side ] = saved?.OpenDocuments?.GetValueOrDefault( side )?.ToList() ?? book.Documents.Select( document => document.Path ).ToList();
        ResourceFor( side, book );
        OpenDocumentPathsFor( side, book );
    }

    private static DocumentViewState RestoreDocumentView( DocumentViewState view, BookSide side, Book book, string path )
    {
        var document = book.FindDocument( path );
        var source = document?.Serialize() ?? Book.Decode( book.Resources[ path ] );
        var blocks = document is null ? [] : DesignDocument.GetBlocks( document.Dom );
        DocumentLocation? NormalizeLocation( DocumentLocation? value )
        {
            if ( value is null )
                return null;
            var id = value.ElementId;
            var target = string.IsNullOrEmpty( id ) ? null : document?.Dom.GetElementById( id );
            int? index = value.BlockIndex is { } candidate && candidate >= 0 && candidate < blocks.Count && ( id is null || target is not null ) ? candidate : null;
            if ( index is null && target is not null )
            {
                for ( var i = 0; i < blocks.Count; i ++ )
                {
                    if ( blocks[ i ] == target || target.Ancestors<IElement>().Contains( blocks[ i ] ) || blocks[ i ].Ancestors<IElement>().Contains( target ) )
                    {
                        index = i;
                        break;
                    }
                }
            }

            var length = target?.TextContent.Length ?? ( index is { } block ? blocks[ block ].TextContent.Length : document?.Dom.Body?.TextContent.Length ?? source.Length );
            return new( side, path, target?.Id, Math.Clamp( value.TextOffset, 0, length ) )
            {
                SourceOffset = value.SourceOffset is { } offset ? Math.Clamp( offset, 0, source.Length ) : null,
                BlockIndex = index
            };
        }
        var position = NormalizeLocation( view.Position );
        DocumentSelection? selection = null;
        if ( view.Selection is { Anchor: { } savedAnchor, Active: { } savedActive } && savedAnchor.Side == side && savedActive.Side == side && savedAnchor.Path == path && savedActive.Path == path )
        {
            selection = new( NormalizeLocation( savedAnchor )!, NormalizeLocation( savedActive )! );
        }

        var selectionStart = Math.Clamp( view.SelectionStart, 0, source.Length );
        var selectionEnd = Math.Clamp( view.SelectionEnd, 0, source.Length );
        if ( selection is null )
        {
            var start = Math.Min( selectionStart, selectionEnd );
            var end = Math.Max( selectionStart, selectionEnd );
            var backward = position?.SourceOffset == start && start < end;
            selection = new( new( side, path )
            {
                SourceOffset = backward ? end : start
            }, new( side, path )
            {
                SourceOffset = backward ? start : end
            } );
        }
        if ( selection.Anchor.SourceOffset is { } anchor && selection.Active.SourceOffset is { } activeOffset )
        {
            selectionStart = Math.Min( anchor, activeOffset );
            selectionEnd = Math.Max( anchor, activeOffset );
        }
        return new()
        {
            Editor = view.Editor is { } editor && Enum.IsDefined( editor ) ? editor : null,
            SelectionStart = selectionStart,
            SelectionEnd = selectionEnd,
            Selection = selection,
            Reading = view.Reading?.Location is { } reading ? new( NormalizeLocation( reading )!, Finite( view.Reading.Fraction, 0, 1, 0 ) ) : null,
            CodeReading = view.CodeReading?.Location is { } codeReading ? new( NormalizeLocation( codeReading )!, Finite( view.CodeReading.Fraction, 0, 1, 0 ) ) : null,
            DesignReading = view.DesignReading?.Location is { } designReading ? new( NormalizeLocation( designReading )!, Finite( view.DesignReading.Fraction, 0, 1, 0 ) ) : null,
            SourceHorizontalOffset = Finite( view.SourceHorizontalOffset, 0, 1e9, 0 ),
            ActiveSubview = view.ActiveSubview == EditorView.Code ? EditorView.Code : EditorView.Design,
            SourceZoom = DocumentViewState.NormalizeZoom( view.SourceZoom ),
            SourceFontSize = DocumentViewState.NormalizeFontSize( view.SourceFontSize ),
            ShowSourceOverview = view.ShowSourceOverview,
            SourceWordWrap = view.SourceWordWrap,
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
            return Enumerable.Repeat( 1d / count, count ).ToList();
        var total = values.Sum();
        return values.Select( v => v / total ).ToList();
    }
}
