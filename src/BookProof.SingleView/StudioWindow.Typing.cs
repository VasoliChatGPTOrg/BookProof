using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Whether the on-screen keyboard leaves less height than the whole workspace needs.</summary>
    private bool _typing;

    /// <summary>
    /// Issue #573: gives the height above the on-screen keyboard to the part of the workspace that takes the typing. The ribbon keeps only its tabs, and the
    /// tabs of the books, the tools under the text and the status bar fold; a ribbon or a tool that has the focus stays. Nothing of it is saved, and
    /// everything returns with the height.
    /// </summary>
    internal void MakeRoomForTyping( bool needed )
    {
        if ( needed == _typing )
            return;
        _typing = needed;
        if ( needed )
        {
            AddHandler( GotFocusEvent, FollowTyping, RoutingStrategies.Bubble, true );
        }
        else
        {
            RemoveHandler( GotFocusEvent, FollowTyping );
        }
        FoldForTyping();
    }

    private void FollowTyping( object? sender, RoutedEventArgs e ) => FoldForTyping();

    private void FoldForTyping()
    {
        RibbonInput.Folded = _typing && !Ribbon.IsKeyboardFocusWithin;
        _panels.ToolsFolded = _typing && !_document.Bottom.IsKeyboardFocusWithin && !LeftHost.IsKeyboardFocusWithin && !InspectorHost.IsKeyboardFocusWithin;
        _document.TabsFolded = _typing;
        _document.FitTabs( this );
        _status.Root.IsVisible = !_typing && !CleanReading;
        ApplyResponsiveWorkspace();
    }
}
