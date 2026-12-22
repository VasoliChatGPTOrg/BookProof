namespace Vipl.BookProof.EpubStructure;

/// <summary>Workspace services shared by the EPUB editors. The host supplies navigation, file access and error reporting.</summary>
public interface IEpubStructureHost<TOwner> : IContentEditHost
{
    EditingSession Session { get; }

    /// <summary>The file commands of the current session, absent when the workspace has none.</summary>
    EpubStructureSession? Files { get; }

    TOwner Owner { get; }
    IEpubStructureDialogs<TOwner> Dialogs { get; }
    bool Closed { get; }
    string? Status { get; set; }
    string ContentsTitle { get; }
    string BookTitle { get; }

    /// <summary>The revision file selected in the book tree, or the document of a selected heading.</summary>
    string? SelectedFile();

    /// <summary>Makes a new document the active one. The refresh that follows shows it.</summary>
    void SelectDocument( string path );

    /// <summary>Shows the committed content of the inspected resource; <paramref name="reveal"/> also brings the inspector forward.</summary>
    void ShowResource( Book book, DocumentLocation location, BookResource resource, string? replacementUnavailable, bool reveal );

    /// <summary>Clears the inspector of a resource that is no longer in its book.</summary>
    void HideResource();

    Task<string?> PickResourceAsync( string title, string[] patterns );

    Task<ImmutableArray<byte>> ReadResourceAsync( string file );

    bool IsExpected( Exception failure );

    void Report( Exception failure, string operation, string context );

    void FollowUp( string command );

    Task OpenAsync( DocumentLocation location );

    Task RefreshAfterStructureChangeAsync();

    /// <summary>Prepares an imported or existing cover. Apply it only after rechecking the captured session and version.</summary>
    Task<Func<Task>?> PrepareCoverAsync( EditingSession session, BookCoverChoice choice );
}
