namespace Vipl.BookProof.EpubStructure;

/// <summary>Workspace services shared by the EPUB editors. The host supplies navigation, file access and error reporting.</summary>
public interface IEpubStructureHost<TOwner>
{
    EditingSession Session { get; }
    TOwner Owner { get; }
    IEpubStructureDialogs<TOwner> Dialogs { get; }
    bool Closed { get; }
    string? Status { get; set; }
    string ContentsTitle { get; }
    string BookTitle { get; }

    Task<string?> PickResourceAsync( string title, string[] patterns );

    Task<ImmutableArray<byte>> ReadResourceAsync( string file );

    bool IsExpected( Exception failure );

    void Report( Exception failure, string operation, string context );

    void FollowUp( string command );

    Task OpenAsync( DocumentLocation location );

    Task RefreshAsync();

    /// <summary>Prepares an imported or existing cover. Apply it only after rechecking the captured session and version.</summary>
    Task<Func<Task>?> PrepareCoverAsync( EditingSession session, BookCoverChoice choice );
}
