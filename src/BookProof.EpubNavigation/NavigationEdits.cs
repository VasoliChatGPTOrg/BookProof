namespace Vipl.BookProof.EpubNavigation;

public static class NavigationEdits
{
    /// <summary>Rebuilds the table of contents from <paramref name="form"/> as one undoable revision transaction.</summary>
    public static Task EditTableOfContentsAsync( this EditingSession session, TocForm form, CancellationToken ct = default )
        => session.EditRevisionAsync( ( book, token ) => TableOfContents.ApplyAsync( book, form, token ), ErrorText.TheTableOfContentsChangedBeforeItWasApplied, ct );

    public static Task EditPageListAsync( this EditingSession session, PageListForm form, IReadOnlyList<PageListEntry> entries, CancellationToken ct = default )
        => session.EditRevisionAsync( ( book, token ) => PageList.ApplyAsync( book, form, entries, token ), ErrorText.ThePageListChangedBeforeItWasApplied, ct );
}
