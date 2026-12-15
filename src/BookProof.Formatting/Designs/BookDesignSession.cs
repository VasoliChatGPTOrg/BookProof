namespace Vipl.BookProof.Formatting;

/// <summary>
/// The changes the book's designs and colors make to an editing session. Each one is one undoable revision transaction
/// that keeps the valid drafts and refuses when the book changed meanwhile.
/// </summary>
public static class BookDesignSession
{
    extension( EditingSession session )
    {
        /// <summary>Applies, saves or deletes one immutable design.</summary>
        public Task ChangeBookThemeAsync( BookThemeChange change, CancellationToken ct = default )
        {
            var captured = change with
            {
                Theme = BookThemes.Validate( change.Theme )
            };
            return session.EditRevisionAsync( Edit( book => BookThemes.Change( book, captured ) ), ErrorText.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
        }

        /// <summary>Commits a book palette as its own stylesheet, linked after the design.</summary>
        public Task ApplyBookPaletteAsync( BookDesignPalette palette, CancellationToken ct = default )
            => session.EditRevisionAsync( Edit( book => BookPalette.Apply( book, palette ) ), FormattingText.TheBookChangedBeforeThePaletteWasApplied, ct );

        /// <summary>Removes the book's own palette so the applied design's colors apply again.</summary>
        public Task UseDesignColorsAsync( CancellationToken ct = default )
            => session.EditRevisionAsync( Edit( BookPalette.Remove ), FormattingText.TheBookChangedBeforeThePaletteWasApplied, ct );

        /// <summary>Saves a custom palette in the book's catalog and applies it.</summary>
        public Task SaveCustomPaletteAsync( BookDesignPalette palette, IEnumerable<string> reserved, CancellationToken ct = default )
        {
            var names = reserved.ToArray();
            return session.EditRevisionAsync( Edit( book =>
            {
                BookPalette.SaveCustom( book, palette, names );
                BookPalette.Apply( book, palette );
            } ), FormattingText.TheBookChangedBeforeThePaletteWasApplied, ct );
        }

        /// <summary>Restores the styling the book had before its first design, keeping every text edit.</summary>
        public Task RestoreOriginalDesignAsync( CancellationToken ct = default )
            => session.EditRevisionAsync( Edit( BookDesignOrigin.Restore ), FormattingText.TheBookChangedBeforeThePaletteWasApplied, ct );
    }

    private static Func<Book, CancellationToken, Task> Edit( Action<Book> edit ) => ( book, _ ) =>
    {
        edit( book );
        return Task.CompletedTask;
    };
}
