using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;

namespace Vipl.BookProof.EditorSurfaces;

public sealed partial class LinkedEditors
{
    public bool HasSplit( BookSide side, string path ) => host.Views[ side ].Editors.ContainsKey( path ) && host.Views[ side ].HasDesign( path );

    public EditorView ReadingInput( BookSide side )
    {
        var path = State.ActiveResources.GetValueOrDefault( side );
        if ( path is null || !host.Views[ side ].Editors.ContainsKey( path ) )
            return EditorView.Design;
        return !HasSplit( side, path ) ? EditorView.Code : State.ViewFor( side, path ).ActiveSubview;
    }

    public void FollowSplitViewport( ReadingPosition reading, EditorView from )
    {
        var location = reading.Location;
        var side = location.Side;
        if ( !CanFollowSplitViewport( location ) )
            return;
        var buffer = Session.Open( side, location.Path );
        if ( !CanLinkSelection( buffer ) || location.BlockIndex is not { } block || !host.Views[ side ].TryGetDesignBlock( ( location.Path, block ), out var target ) )
            return;
        var scroll = target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
        if ( scroll?.Content is not Control )
            return;
        var model = SourceLocationModel( buffer );
        var follower = from == EditorView.Code ? EditorView.Design : EditorView.Code;
        using ( host.Restoring.Enter() )
        {
            var followed = from == EditorView.Code ? ShowInDesign( reading, target, scroll, model ) : ShowInCode( reading, buffer, model, target, host.Views[ side ].Editors[ location.Path ] );
            if ( followed is null )
                return;
            host.Store( followed, follower, false );
            host.UpdateLayout();
        }
    }

    /// <summary>Linked scrolling follows only the active source's healthy Split while no render, restore, write or selected-change move runs.</summary>
    private bool CanFollowSplitViewport( DocumentLocation location )
    {
        var side = location.Side;
        if ( host.Rendering || host.Restoring.Suppressed || host.ScrollBlocked || State.ActiveSide != side || !State.IsSplitScrollLinked( side ) || !HasSplit( side, location.Path ) )
            return false;
        return !Session.Buffers.Any( b => b.Side == side && b.Path == State.ActiveResources.GetValueOrDefault( side ) && b.Error is not null );
    }

    /// <summary>Scrolls Design so that the line of a Code reading stands at its top, too, and returns the place that Design then shows.</summary>
    public static ReadingPosition ShowInDesign( ReadingPosition reading, Control target, ScrollViewer scroll, DesignDocument model )
    {
        var location = reading.Location;
        var display = EditableDesignParagraph.DisplayOf( target );
        var textOffset = Math.Clamp( location.TextOffset, 0, model.Blocks[ location.BlockIndex!.Value ].TextContent.Length );
        var rect = display is null ? default : display.TextLayout.HitTestTextPosition( DesignTextSelection.DisplayOffset( display, textOffset ) );
        var within = rect.Top + reading.Fraction * Math.Max( 1, rect.Height );
        scroll.Offset = new( scroll.Offset.X, ( target.TranslatePoint( default, ( Visual ) scroll.Content! )?.Y ?? 0 ) + within );
        return new( location with
        {
            SourceOffset = null,
            TextOffset = 0
        }, Math.Clamp( within / Math.Max( 1, target.Bounds.Height ), 0, 1 ) );
    }

    /// <summary>
    /// Scrolls Code to the source of the Design line at the reading fraction and returns the place that Code then shows. A line without a source offset is not followed.
    /// </summary>
    public ReadingPosition? ShowInCode( ReadingPosition reading, SourceBuffer buffer, DesignDocument model, Control target, TextEditor code )
    {
        var location = reading.Location;
        var ( text, fraction ) = DesignLineAt( EditableDesignParagraph.DisplayOf( target ), reading.Fraction * target.Bounds.Height );
        var semantic = location with
        {
            TextOffset = Math.Clamp( text, 0, model.Blocks[ location.BlockIndex!.Value ].TextContent.Length ),
            SourceOffset = null
        };
        if ( model.SourceOffsetAtLocation( semantic ) is not { } raw )
            return null;
        var position = code.Document.GetLocation( raw );
        code.ScrollTo( position.Line, position.Column );
        host.UpdateLayout();
        var textView = code.TextArea.TextView;
        var point = textView.GetVisualPosition( new TextViewPosition( position.Line, position.Column ), VisualYPosition.LineTop );
        if ( host.Views[ location.Side ].CodeScroll is { Content: Control content } outer && outer.IsVisualAncestorOf( code ) &&
             textView.TranslatePoint( point - textView.ScrollOffset, content ) is { } translated )
        {
            outer.Offset = new( Math.Max( 0, translated.X - outer.Viewport.Width / 2 ), Math.Max( 0, translated.Y + fraction * textView.DefaultLineHeight ) );
        }
        else
        {
            BookPaneViews.ScrollNativeCode( code, y: point.Y + fraction * textView.DefaultLineHeight );
        }

        return new( SourceLocation( buffer, raw ), fraction );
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

    public void RestoreCodeViewport( BookSide side, ReadingPosition? reading )
    {
        if ( reading is null || !host.Views[ side ].Editors.TryGetValue( reading.Location.Path, out var code ) )
            return;
        var buffer = Session.Open( side, reading.Location.Path );
        var offset = ResolveSourceOffset( buffer, reading.Location, 0 );
        var x = State.ViewFor( side, reading.Location.Path ).SourceHorizontalOffset;
        host.Views[ side ].ScrollCodeLine( code, offset, reading.Fraction, x );
    }

    public void RestoreDesignViewport( BookSide side, ReadingPosition? reading )
    {
        if ( reading is null )
            return;
        var location = reading.Location;
        var view = State.ViewFor( side, location.Path );
        var semantic = location.BlockIndex is null && location.ElementId is null && view.Position is { BlockIndex: not null } caret ? caret : location;
        if ( ( semantic.BlockIndex ?? BlockOf( Session.Open( side, location.Path ), semantic ) ) is { } block )
        {
            host.Views[ side ].ScrollDesignBlock( location.Path, block, reading.Fraction, reading.OffBand );
        }
    }
}
