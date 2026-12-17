using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Window operations needed while a follower changes chapter or scrolls to an existing editor.</summary>
public interface ISynchronizedBookHost
{
    EditingSession Session { get; }
    bool PdfFocused { get; }

    void UpdateLayout();

    void UpdateTabs();

    void Rebuild( BookSide side );

    void StoreReading( ReadingPosition reading );

    int SourceOffset( SourceBuffer buffer, DocumentLocation location );
}

/// <summary>Applies a semantic synchronization plan to Code and Design without treating follower movement as input.</summary>
public sealed class SynchronizedBooks( ISynchronizedBookHost host, DocumentViews panes, SyncScrollAnimator animator,
    SuppressionScope synchronizing, SuppressionScope restoring )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private static string Caption( BookSide side ) => side == BookSide.Original ? ControlsText.Original : ControlsText.Revision;

    /// <summary>Positions the followers and returns the motions, owned by <paramref name="operation"/>, that bring smooth followers onto their targets.</summary>
    public List<Task> Apply( IReadOnlyList<NavigationTarget> targets, double fraction, bool reading, List<string> messages, CancellationToken operation )
    {
        var motions = new List<Task>();
        using ( synchronizing.Enter() )
        {
            using ( restoring.Enter() )
            {
                foreach ( var target in targets )
                {
                    if ( Unavailable( target.Location ) is { } unavailableLocation )
                    {
                        messages.Add( unavailableLocation );
                        continue;
                    }
                    var buffer = Session.Open( target.Location.Side, target.Location.Path );
                    var targetView = State.ViewFor( target.Location.Side, target.Location.Path );
                    if ( buffer.Error is not null && targetView.Editor is EditorView.Code or EditorView.Split )
                    {
                        messages.Add( ControlsText.Format( DocumentSurfacesText.SyncRetainedInvalidDraft, Caption( target.Location.Side ) ) );
                        continue;
                    }
                    if ( PositionSynchronizedBook( buffer, target.Location, fraction, !reading, operation ) is { } motion )
                    {
                        motions.Add( motion );
                    }

                    if ( target.Approximate )
                    {
                        messages.Add( ControlsText.Format( DocumentSurfacesText.SyncApproximateMatch, Caption( target.Location.Side ) ) );
                    }
                }
                host.UpdateLayout();
            }
        }
        return motions;
    }

    public string? Unavailable( DocumentLocation location ) =>
        Session.BookFor( location.Side )?.FindDocument( location.Path ) is null ?
            ControlsText.Format( DocumentSurfacesText.HTMLSourceIsUnavailable, Caption( location.Side ), location.Path ) : null;

    /// <summary>
    /// Positions a follower book; a smooth Design follower returns the motion that brings it onto the target, which stops where
    /// it is when <paramref name="operation"/> is cancelled.
    /// </summary>
    private Task? PositionSynchronizedBook( SourceBuffer buffer, DocumentLocation location, double fraction, bool selection, CancellationToken operation )
    {
        var side = location.Side;
        var path = location.Path;
        var view = State.ViewFor( side, path );
        var previousPath = State.ActiveResources.GetValueOrDefault( side );
        var resourceChanged = previousPath != path;
        if ( resourceChanged && previousPath is not null )
        {
            view.Editor ??= State.ViewFor( side, previousPath ).Editor;
        }

        if ( DocumentViewport.RememberDocument( State, side, path ) )
        {
            if ( !host.PdfFocused )
            {
                State.Editor = view.Editor ?? EditorView.Design;
            }

            host.UpdateTabs();
        }
        var rendered = panes[ side ].Editors.ContainsKey( path ) || panes[ side ].HasDesign( path );
        var scope = State.ScopeFor( side, Session.BookFor( side )! );
        if ( resourceChanged && scope == BookViewScope.CurrentHtml || scope == BookViewScope.EntireEpub && !rendered )
        {
            host.Rebuild( side );
        }

        if ( selection )
        {
            view.Position = location;
            view.Selection = new( location, location );
            view.SelectionStart = view.SelectionEnd = location.SourceOffset ?? 0;
        }
        host.StoreReading( new( location, fraction ) );
        if ( panes[ side ].Editors.TryGetValue( path, out var code ) )
        {
            var offset = host.SourceOffset( buffer, location );
            if ( selection )
            {
                code.Select( offset, 0 );
                code.CaretOffset = offset;
            }
            panes[ side ].ScrollCodeLine( code, offset, fraction );
        }
        if ( location.BlockIndex is not { } block )
            return null;
        var views = panes[ side ];
        Task? motion = null;
        Control? target;
        if ( State.SmoothSync && views.DesignScroll is { } scroll && views.DesignBlockOffset( path, block, fraction ) is not null )
        {
            views.TryGetDesignBlock( ( path, block ), out target );
            motion = animator.MoveAsync( scroll,
                () => scroll.Offset.Y,
                offset => scroll.Offset = new( scroll.Offset.X, offset ),
                () => ReferenceEquals( views.DesignScroll, scroll ) ? views.DesignBlockOffset( path, block, fraction ) : null,
                () => scroll.Viewport.Height,
                operation );
        }
        else
        {
            target = views.ScrollDesignBlock( path, block, fraction );
        }

        if ( selection && EditableDesignParagraph.DisplayOf( target ) is { } display )
        {
            DesignTextSelection.Select( display, location.TextOffset, location.TextOffset );
        }

        return motion;
    }
}
