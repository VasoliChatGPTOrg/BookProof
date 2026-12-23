using System.Collections.Immutable;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Shares the editor surface and its layout lifetime without requiring the optional source editing commands.</summary>
public interface ILinkedEditorHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    bool Rendering { get; }
    SuppressionScope Restoring { get; }
    bool ScrollBlocked { get; }
    bool PdfFocused { get; }

    ( int Anchor, int Active ) Capture( TextEditor editor );

    void Restore( TextEditor editor, int anchor, int active );

    void Reveal( TextEditor editor );

    void UpdateLayout();

    void RefreshSelection();

    /// <summary>The paragraph and the status of the window follow the caret of the Code in which the reader works.</summary>
    void FollowCaret( SourceBuffer buffer, int offset );

    void Moved( BookSide side, bool code );

    void Store( ReadingPosition reading, EditorView renderer, bool logical );

    void ScrollLinkChanged();

    void Report( string message );
}

/// <summary>Maps directional selections and viewport positions between Code and Design for the current draft.</summary>
public sealed partial class LinkedEditors( ILinkedEditorHost host )
{
    private const string ScrollLink = "split-scroll-link";

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [ ( ScrollLink, "ToggleCodeAndDesignLinkedScrolling", "link" ) ];

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration => router.Register( ScrollLink, ToggleScrollLink, ScrollLinkUnavailable );

    /// <summary>Only a book source that shows Code beside Design has two views to link.</summary>
    public string? ScrollLinkUnavailable() => host.PdfFocused || State.ActivePath is not { } path || !HasSplit( State.ActiveSide, path )
        ? DocumentSurfacesText.UseSplitInABookSourceToLinkIts : null;

    private void ToggleScrollLink()
    {
        var linked = !State.IsSplitScrollLinked( State.ActiveSide );
        State.SplitScrollLinks[ State.ActiveSide ] = linked;
        host.ScrollLinkChanged();
        host.Report( linked ? DocumentSurfacesText.CodeAndDesignScrollingLinkedForThisSource : DocumentSurfacesText.CodeAndDesignScrollIndependentlyForThisSource );
    }
}
