using AngleSharp.Dom;

namespace Vipl.BookProof.RichContent;

/// <summary>What the rich content commands ask of the workspace that shows the book (#646).</summary>
public interface IRichContentHost<TOwner>
{
    TOwner Owner { get; }
    IRichContentDialogs<TOwner> Dialogs { get; }
    EditingSession Session { get; }

    /// <summary>The element at the caret or at the end of the selection, or null when no valid XHTML source shows one.</summary>
    IElement? SelectedElement { get; }

    /// <summary>The lists that the selected blocks are in.</summary>
    ListSelectionState SelectedLists { get; }

    /// <summary>Why the selected content cannot be edited now, or null.</summary>
    string? EditingUnavailable();

    /// <summary>Why the validation profile of the project refuses these elements, or null when it allows them all.</summary>
    string? ElementsUnavailable( string[] elements );

    /// <summary>Runs one edit of the selected content, unless the command is refused there.</summary>
    Task RunAtSelectionAsync( string command, Func<IContentEdit, Task> edit );

    /// <summary>The printed page labels that the calibration assigns to a page of the scan.</summary>
    Task<string[]> PrintedLabelsAsync( int scanPage );

    /// <summary>Shows the range selected in Design again after an edit has rebuilt its blocks.</summary>
    void ShowDesignRange( SourceBuffer buffer );

    void ShowToggle( string command, bool? shown );

    void Report( string status );

    Task RefreshAfterStructureChangeAsync();
}
