using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private bool HasSplit( BookSide side, string path ) => Views[ side ].Editors.ContainsKey( path ) && Views[ side ].HasDesign( path );

    private EditorView ReadingInput( BookSide side )
    {
        var path = State.ActiveResources.GetValueOrDefault( side );
        if ( path is null )
            return EditorView.Design;
        if ( !Views[ side ].Editors.ContainsKey( path ) )
            return EditorView.Design;
        return !HasSplit( side, path ) ? EditorView.Code : State.ViewFor( side, path ).ActiveSubview;
    }

    private void ActivateRenderedSubview( BookSide side, string path, EditorView renderer )
    {
        var view = State.ViewFor( side, path );
        view.ActiveSubview = renderer;
        if ( _rendering || _restoringLocations )
            return;
        _bookRevealReads.Remove( side );
        view.Editor = HasSplit( side, path ) ? EditorView.Split : renderer;
        ActivateBookSource( side, path );
        UpdateActiveDocumentTabs();
    }

    private void ToggleSplitScrolling()
    {
        if ( SplitScrollingUnavailable() is { } unavailable )
        {
            GlobalStatus.Text = unavailable;
            return;
        }
        State.SplitScrollLinks[ State.ActiveSide ] = !State.IsSplitScrollLinked( State.ActiveSide );
        UpdateSyncControls();
        GlobalStatus.Text = State.IsSplitScrollLinked( State.ActiveSide ) ? UiText.CodeAndDesignScrollingLinkedForThisSource : UiText.CodeAndDesignScrollIndependentlyForThisSource;
    }

    private string? SplitScrollingUnavailable() => _pdfFocused || State.ActivePath is not { } path || !HasSplit( State.ActiveSide, path ) ? UiText.UseSplitInABookSourceToLinkIts : null;

    private void FollowSplitViewport( ReadingPosition reading, EditorView from )
    {
        var location = reading.Location;
        var side = location.Side;
        if ( !CanFollowSplitViewport( location ) )
            return;
        var buffer = Session.Open( side, location.Path );
        if ( !CanLinkSelection( buffer ) || location.BlockIndex is not { } block || !Views[ side ].TryGetDesignBlock( ( location.Path, block ), out var target ) )
            return;
        var scroll = target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
        if ( scroll?.Content is not Control surface )
            return;
        var model = SourceLocationModel( buffer );
        var length = model.Blocks[ block ].TextContent.Length;
        _restoringLocations = true;
        try
        {
            if ( from == EditorView.Code )
            {
                FollowCodeInDesign( reading, target, scroll, surface, length );
            }
            else
            {
                FollowDesignInCode( reading, buffer, model, target, length );
            }
        }
        finally
        {
            _restoringLocations = false;
        }
    }

    /// <summary>Linked scrolling follows only the active source's healthy Split while no render, restore, write or selected-change move runs.</summary>
    private bool CanFollowSplitViewport( DocumentLocation location )
    {
        var side = location.Side;
        if ( _rendering || _restoringLocations || _capturingWorkspaceReading || _closed || FileWriteInProgress || _pdfFocused || State.ActiveSide != side || !State.IsSplitScrollLinked( side ) || !HasSplit( side, location.Path ) )
            return false;
        if ( !SelectedChangeTask.IsCompleted && _changeWork.IsRunning )
            return false;
        return !Session.Buffers.Any( b => b.Side == side && b.Path == State.ActiveResources.GetValueOrDefault( side ) && b.Error is not null );
    }

    /// <summary>Scrolls Design so the Code reading's text offset and fraction land at the same paragraph line.</summary>
    private void FollowCodeInDesign( ReadingPosition reading, Control target, ScrollViewer scroll, Control surface, int length )
    {
        var location = reading.Location;
        var display = EditableDesignParagraph.DisplayOf( target );
        var textOffset = Math.Clamp( location.TextOffset, 0, length );
        var rect = display is null ? default : display.TextLayout.HitTestTextPosition( DesignTextSelection.DisplayOffset( display, textOffset ) );
        var within = rect.Top + reading.Fraction * Math.Max( 1, rect.Height );
        scroll.Offset = new( scroll.Offset.X, ( target.TranslatePoint( default, surface )?.Y ?? 0 ) + within );
        StoreRendererReading( new( location with
        {
            SourceOffset = null,
            TextOffset = 0
        }, Math.Clamp( within / Math.Max( 1, target.Bounds.Height ), 0, 1 ) ),
            EditorView.Design,
            false );
        UpdateLayout();
    }

    /// <summary>Scrolls Code to the source offset of the Design line at the reading fraction; a line without a source offset is not followed.</summary>
    private void FollowDesignInCode( ReadingPosition reading, SourceBuffer buffer, DesignDocument model, Control target, int length )
    {
        var location = reading.Location;
        var side = location.Side;
        var y = reading.Fraction * target.Bounds.Height;
        var ( text, fraction ) = DesignLineAt( EditableDesignParagraph.DisplayOf( target ), y );
        var semantic = location with
        {
            TextOffset = Math.Clamp( text, 0, length ),
            SourceOffset = null
        };
        var raw = model.SourceOffsetAtLocation( semantic );
        if ( raw is null )
            return;
        var code = Views[ side ].Editors[ location.Path ];
        var position = code.Document.GetLocation( raw.Value );
        code.ScrollTo( position.Line, position.Column );
        UpdateLayout();
        var textView = code.TextArea.TextView;
        var point = textView.GetVisualPosition( new TextViewPosition( position.Line, position.Column ), VisualYPosition.LineTop );
        if ( Views[ side ].CodeScroll is { Content: Control content } outer && textView.TranslatePoint( point - textView.ScrollOffset, content ) is { } translated )
        {
            outer.Offset = new( Math.Max( 0, translated.X - outer.Viewport.Width / 2 ), Math.Max( 0, translated.Y + fraction * textView.DefaultLineHeight ) );
        }
        else
        {
            BookPaneViews.ScrollNativeCode( code, y: point.Y + fraction * textView.DefaultLineHeight );
        }

        StoreRendererReading( new( SourceLocation( buffer, raw.Value ), fraction ), EditorView.Code, false );
        UpdateLayout();
    }

    /// <summary>The first text index of the visible Design line at <paramref name="y"/> and the position within that line.</summary>
    private static ( int Text, double Fraction ) DesignLineAt( SelectableTextBlock? display, double y )
    {
        if ( display?.IsVisible != true )
        {
            return ( 0, 0 );
        }

        var top = 0d;
        var text = 0;
        foreach ( var line in display.TextLayout.TextLines )
        {
            if ( y < top + line.Height )
            {
                return ( DesignTextSelection.TextOffset( display, line.FirstTextSourceIndex ), Math.Clamp( ( y - top ) / Math.Max( 1, line.Height ), 0, 1 ) );
            }

            top += line.Height;
            text = line.FirstTextSourceIndex;
        }

        return ( DesignTextSelection.TextOffset( display, text ), 0 );
    }

    private void RestoreCodeViewport( BookSide side, ReadingPosition? reading )
    {
        if ( reading is null || !Views[ side ].Editors.TryGetValue( reading.Location.Path, out var code ) )
            return;
        var buffer = Session.Open( side, reading.Location.Path );
        var offset = ResolveSourceOffset( buffer, reading.Location, 0 );
        var x = State.ViewFor( side, reading.Location.Path ).SourceHorizontalOffset;
        Views[ side ].ScrollCodeLine( code, offset, reading.Fraction, x );
    }

    private void RestoreDesignViewport( BookSide side, ReadingPosition? reading )
    {
        if ( reading is null )
            return;
        var location = reading.Location;
        var view = State.ViewFor( side, location.Path );
        var semantic = location.BlockIndex is null && location.ElementId is null && view.Position is { BlockIndex: not null } caret ? caret : location;
        var index = semantic.BlockIndex;
        if ( index is null && Session.Open( side, location.Path ).Error is null )
        {
            index = SourceLocationModel( Session.Open( side, location.Path ) ).BlockAtAnchor( semantic.ElementId, semantic.SourceOffset );
        }

        if ( index is { } block )
        {
            Views[ side ].ScrollDesignBlock( location.Path, block, reading.Fraction );
        }
    }
}
