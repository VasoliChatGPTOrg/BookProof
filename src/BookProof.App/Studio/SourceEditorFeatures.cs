using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TextEditor = AvaloniaEdit.TextEditor;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using BookProof.Core;

namespace BookProof.App;

/// <summary>Owns disposable, view-only analysis and decoration for one native source editor.</summary>
internal sealed class SourceEditorFeatures:IBackgroundRenderer, IDisposable
{
    private static readonly SemaphoreSlim Workers = new( 2 );
    private readonly StudioWindow _owner;
    private readonly TextEditor _editor;
    private readonly DocumentViewState _view;
    private readonly bool? _css;
    private readonly Func<bool> _current;
    private readonly DispatcherTimer _timer = new( )
    {
        Interval = TimeSpan.FromMilliseconds( 180 )
    };
    private readonly List<IDisposable> _bindings = [ ];
    private CancellationTokenSource? _cancellation;
    private SourceLayoutAnalysis? _analysis;
    private int _generation, _appliedGeneration = - 1;
    private bool _disposed;
    private List<TextAnchor> _collapsed = [ ];
    internal FoldingManager? Manager
    {
        get;
    }
    internal Task AnalysisTask
    {
        get; private set;
    } = Task.CompletedTask;
    internal bool HasCurrentAnalysis=>! _disposed && _appliedGeneration == _generation && _analysis != null;
    internal string? AnalysisError
    {
        get; private set;
    }
    internal bool Truncated=>HasCurrentAnalysis && _analysis !.Truncated;
    internal int GuideSegmentsDrawn
    {
        get; private set;
    }
    internal int BracketRectanglesDrawn
    {
        get; private set;
    }
    public KnownLayer Layer=>KnownLayer.Selection;
    internal SourceEditorFeatures( StudioWindow owner, TextEditor editor, DocumentViewState view, bool? css, Func<bool> current )
    {
        _owner = owner;
        _editor = editor;
        _view = view;
        _css = css;
        _current = current;
        editor.WordWrap = view.SourceWordWrap;
        editor.Options.AcceptsTab = true;
        editor.Options.IndentationSize = view.SourceIndentationSize;
        editor.Options.ConvertTabsToSpaces = view.SourceTabsToSpaces;
        if ( view.SourceFolding && css != null )
        {
            Manager = FoldingManager.Install( editor.TextArea );
            var margin = editor.TextArea.LeftMargins.OfType<FoldingMargin>( ).Single( );
            _bindings.Add( margin.Bind( FoldingMargin.FoldingMarkerBrushProperty, owner.GetResourceObservable( "Studio.Muted" ) ) );
            _bindings.Add( margin.Bind( FoldingMargin.FoldingMarkerBackgroundBrushProperty, owner.GetResourceObservable( "Studio.Editor.Background" ) ) );
            _bindings.Add( margin.Bind( FoldingMargin.SelectedFoldingMarkerBrushProperty, owner.GetResourceObservable( "Studio.Accent" ) ) );
            _bindings.Add( margin.Bind( FoldingMargin.SelectedFoldingMarkerBackgroundBrushProperty, owner.GetResourceObservable( "Studio.Editor.Background" ) ) );
        }
        editor.TextArea.TextView.BackgroundRenderers.Add( this );
        editor.TextChanged += Changed;
        editor.TextArea.Caret.PositionChanged += CaretChanged;
        owner.ActualThemeVariantChanged += ThemeChanged;
        _timer.Tick += Tick;
        Queue( );
    }
    private void Tick( object? sender, EventArgs args )
    {
        _timer.Stop( );
        AnalysisTask = AnalyzeAsync( );
    }
    internal Task UpdateNow( )
    {
        _timer.Stop( );
        AnalysisTask = AnalyzeAsync( );
        return AnalysisTask;
    }
    private void Changed( object? sender, EventArgs args )=>Queue( );
    private void CaretChanged( object? sender, EventArgs args )=>Invalidate( );
    private void ThemeChanged( object? sender, EventArgs args )=>Invalidate( );
    private void Invalidate( )
    {
        if ( ! _disposed )
        {
            _editor.TextArea.TextView.InvalidateLayer( Layer );
        }
    }
    private void Queue( )
    {
        if ( _disposed )
            return;
        _generation ++;
        _cancellation?.Cancel( );
        _cancellation?.Dispose( );
        _cancellation = null;
        _timer.Stop( );
        AnalysisError = null;
        if ( Manager != null )
        {
            if ( Manager.AllFoldings.Any( ) )
            {
                _collapsed = Manager.AllFoldings.Where( fold=>fold.IsFolded ).Select( fold=>_editor.Document.CreateAnchor( fold.StartOffset ) ).ToList( );
            }

            Manager.Clear( );
        }
        Invalidate( );
        if ( _css != null && ( _view.SourceFolding || _view.SourceMatchBrackets ) )
        {
            _timer.Start( );
        }
    }
    private async Task AnalyzeAsync( )
    {
        if ( _disposed || _css == null || ! _current( ) )
            return;
        _cancellation?.Cancel( );
        _cancellation?.Dispose( );
        _cancellation = new( );
        var token = _cancellation.Token;
        var generation = _generation;
        var text = _editor.Text;
        try
        {
            await Workers.WaitAsync( token );
            SourceLayoutAnalysis result;
            try
            {
                result = await Task.Run( ( )=>SourceLayout.Analyze( text, _css.Value, token ), token );
            }
            finally
            {
                Workers.Release( );
            }
            if ( token.IsCancellationRequested || _disposed || generation != _generation || ! _current( ) )
                return;
            _analysis = result;
            _appliedGeneration = generation;
            AnalysisError = null;
            if ( Manager != null )
            {
                Manager.UpdateFoldings( result.Folds.Select( fold=>new NewFolding( fold.Offset, fold.Offset + fold.Length )
                {
                    Name = "… " + ( fold.Label.Length > 60 ? fold.Label[ .. 60 ] + "…":fold.Label )
                } ),
- 1 );
                var collapsed = _collapsed.Where( anchor=>! anchor.IsDeleted ).Select( anchor=>anchor.Offset ).ToHashSet( );
                foreach ( var fold in Manager.AllFoldings )
                {
                    fold.IsFolded = collapsed.Contains( fold.StartOffset ) && ! ( _editor.CaretOffset > fold.StartOffset && _editor.CaretOffset < fold.EndOffset );
                }
            }
            Invalidate( );
            _owner.UpdateSourceFeatureContext( _editor );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( ! _disposed && generation == _generation && _current( ) )
            {
                _analysis = null;
                _appliedGeneration = - 1;
                AnalysisError = "Source folding/matching unavailable: " + ex.Message;
                Manager?.Clear( );
                Invalidate( );
                _owner.UpdateSourceFeatureContext( _editor );
            }
        }
    }
    internal void Reveal( int offset, int length )
    {
        if ( _disposed || Manager == null )
            return;
        var end = offset + length;
        foreach ( var fold in Manager.AllFoldings )
        {
            if ( offset < fold.EndOffset && end > fold.StartOffset || length == 0 && offset > fold.StartOffset && offset < fold.EndOffset )
            {
                fold.IsFolded = false;
            }
        }
    }
    internal void Fold( string command )
    {
        if ( _disposed || ! _current( ) || ! HasCurrentAnalysis || Manager == null )
            return;
        if ( command == "source-toggle-fold" )
        {
            var caret = _editor.CaretOffset;
            var header = _analysis !.Folds.Where( fold=>caret >= fold.HeaderOffset && caret <= fold.Offset ).OrderBy( fold=>fold.Length ).FirstOrDefault( );
            var fold = header == null ? null:Manager.AllFoldings.FirstOrDefault( fold=>fold.StartOffset == header.Offset );
            fold ??= Manager.AllFoldings.Where( fold=>_editor.Document.GetLineByOffset( fold.StartOffset ).LineNumber == _editor.TextArea.Caret.Line ).OrderBy( fold=>fold.EndOffset - fold.StartOffset ).FirstOrDefault( )
                ?? Manager.AllFoldings.Where( fold=>caret >= fold.StartOffset && caret <= fold.EndOffset ).OrderBy( fold=>fold.EndOffset - fold.StartOffset ).FirstOrDefault( );
            if ( fold != null )
            {
                fold.IsFolded = ! fold.IsFolded;
            }
        }
        else
        {
            foreach ( var fold in Manager.AllFoldings )
            {
                fold.IsFolded = command == "source-collapse-folds";
            }
        }

        _collapsed = Manager.AllFoldings.Where( fold=>fold.IsFolded ).Select( fold=>_editor.Document.CreateAnchor( fold.StartOffset ) ).ToList( );
    }
    public void Draw( TextView textView, DrawingContext context )
    {
        GuideSegmentsDrawn = BracketRectanglesDrawn = 0;
        if ( _disposed || ! textView.VisualLinesValid )
            return;
        IBrush? Brush( string key )=>_owner.FindResource( _owner.ActualThemeVariant, key ) as IBrush;
        var visible = new Rect( textView.Bounds.Size );
        foreach ( var ancestor in textView.GetVisualAncestors( ).OfType<Control>( ).Where( control=>control is ScrollViewer || control.ClipToBounds ) )
        {
            if ( ancestor.TranslatePoint( default, textView ) is { } origin )
            {
                visible = visible.Intersect( new Rect( origin, ancestor.Bounds.Size ) );
            }
        }

        if ( visible.Width <= 0 || visible.Height <= 0 )
            return;
        using var clip = context.PushClip( visible );
        if ( _view.SourceIndentationGuides && Brush( "Studio.Border" ) is { } guide )
        {
            var pen = new Pen( guide, 1 );
            foreach ( var visual in textView.VisualLines )
            {
                if ( visual.VisualTop + visual.Height - textView.ScrollOffset.Y < visible.Top || visual.VisualTop - textView.ScrollOffset.Y > visible.Bottom )
                    continue;
                var line = visual.FirstDocumentLine;
                var columns = 0;
                for ( var index = 0; index < Math.Min( line.Length, 4096 ); index ++ )
                {
                    var value = _editor.Document.GetCharAt( line.Offset + index );
                    if ( value == ' ' )
                    {
                        columns ++;
                    }
                    else if ( value == '\t' )
                    {
                        columns += _view.SourceIndentationSize - columns % _view.SourceIndentationSize;
                    }
                    else
                        break;
                }
                for ( var column = _view.SourceIndentationSize; column <= Math.Min( columns, 320 ); column += _view.SourceIndentationSize )
                {
                    var point = visual.GetVisualPosition( 0, VisualYPosition.LineTop ) - textView.ScrollOffset + new Vector( column * textView.WideSpaceWidth, 0 );
                    context.DrawLine( pen, new( point.X - 1, point.Y ), new( point.X - 1, visual.VisualTop + visual.Height - textView.ScrollOffset.Y ) );
                    GuideSegmentsDrawn ++;
                }
            }
        }
        if ( _view.SourceMatchBrackets && HasCurrentAnalysis && _analysis !.PairAt( _editor.CaretOffset ) is { } pair && Brush( "Studio.Accent" ) is { } accent )
        {
            foreach ( var span in new[ ]
            {
                pair.Opening,
                pair.Closing
            } )
            {
                foreach ( var rect in BackgroundGeometryBuilder.GetRectsForSegment( textView, new SimpleSegment( span.Offset, span.Length ) ) )
                {
                    if ( ! rect.Intersects( visible ) )
                        continue;
                    context.DrawRectangle( null, new Pen( accent, 1.5 ), rect.Inflate( .5 ) );
                    BracketRectanglesDrawn ++;
                }
            }
        }
    }
    public void Dispose( )
    {
        if ( _disposed )
            return;
        _disposed = true;
        _timer.Stop( );
        _timer.Tick -= Tick;
        _cancellation?.Cancel( );
        _cancellation?.Dispose( );
        _cancellation = null;
        _editor.TextChanged -= Changed;
        _editor.TextArea.Caret.PositionChanged -= CaretChanged;
        _owner.ActualThemeVariantChanged -= ThemeChanged;
        _editor.TextArea.TextView.BackgroundRenderers.Remove( this );
        foreach ( var binding in _bindings )
        {
            binding.Dispose( );
        }

        if ( Manager != null )
        {
            FoldingManager.Uninstall( Manager );
        }
    }
}
