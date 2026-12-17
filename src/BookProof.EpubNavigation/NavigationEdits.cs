using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

public static class NavigationEdits
{
    extension( EditingSession session )
    {
        /// <summary>Rebuilds the table of contents from <paramref name="form"/> as one undoable revision transaction.</summary>
        public Task EditTableOfContentsAsync( TocForm form, CancellationToken ct = default )
            => session.EditRevisionAsync( ( book, token ) => TableOfContents.ApplyAsync( book, form, token ), EpubNavigationErrors.TheTableOfContentsChangedBeforeItWasApplied, ct );

        public Task EditPageListAsync( PageListForm form, IReadOnlyList<PageListEntry> entries, CancellationToken ct = default )
            => session.EditRevisionAsync( ( book, token ) => PageList.ApplyAsync( book, form, entries, token ), EpubNavigationErrors.ThePageListChangedBeforeItWasApplied, ct );
    }
}
