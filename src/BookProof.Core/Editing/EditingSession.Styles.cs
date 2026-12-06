namespace Vipl.BookProof.Core;

public sealed record ParagraphSelection( BookSide Side, string Path, int Index, int Revision );

public sealed partial class EditingSession
{
    public Task ApplyStyleAsync( ParagraphSelection selection, string styleId, CancellationToken ct = default )
    {
        CheckParagraphSelection( selection );
        var style = BookStyles.Catalog( Project.After! ).FirstOrDefault( s => s.Id == styleId ) ?? throw new InvalidDataException( ErrorText.TheNamedStyleNoLongerExists );
        return StyleTransactionAsync( book => BookStyles.Apply( book, selection.Path, selection.Index, style ), ct );
    }

    /// <summary>Aligns the selected paragraphs with a managed alignment class as one undoable transaction.</summary>
    public Task AlignParagraphsAsync( ParagraphSelection selection, ImmutableArray<int> indices, string alignment, CancellationToken ct = default )
        => ApplyParagraphPropertiesAsync( selection, indices, new Dictionary<string, string>
        {
            [ CssProperties.TextAlign ] = alignment
        }, ct );

    /// <summary>Changes only the requested properties of the selected paragraphs, without changing their named styles.</summary>
    public Task ApplyParagraphPropertiesAsync( ParagraphSelection selection, ImmutableArray<int> indices,
        IReadOnlyDictionary<string, string> properties, CancellationToken ct = default )
    {
        CheckParagraphSelection( selection );
        var inputs = DirectFormatting.ValidateProperties( properties );
        var profile = Project.Profile;
        return RevisionTransactionAsync( ( book, token ) => DirectFormatting.ParagraphsAsync( book, selection.Path, indices, inputs, profile, token ),
            ErrorText.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
    }

    /// <summary>Gives the selected paragraphs another paragraph tag as one undoable transaction.</summary>
    public Task RetagParagraphsAsync( ParagraphSelection selection, ImmutableArray<int> indices, string tag, CancellationToken ct = default )
    {
        CheckParagraphSelection( selection );
        return StyleTransactionAsync( book => BookStyles.Retag( book, selection.Path, indices, tag ), ct );
    }

    /// <summary>Refuses a paragraph selection in the Original, in an older revision of its document or in an invalid draft.</summary>
    private void CheckParagraphSelection( ParagraphSelection selection )
    {
        if ( selection.Side != BookSide.Revision )
        {
            throw new BookOperationRefusedException( ErrorText.TheOriginalIsReadOnly );
        }

        var buffer = Open( selection.Side, selection.Path );
        if ( buffer.Revision != selection.Revision )
        {
            throw new BookOperationRefusedException( ErrorText.TheParagraphSelectionIsStaleSelectItAgain );
        }

        if ( buffer.Error is not null )
        {
            throw new InvalidDataException( ErrorText.FixTheXHTMLDraftBeforeApplyingAParagraphStyle );
        }
    }

    public Task ModifyStyleAsync( NamedStyle style, CancellationToken ct = default )
    {
        var validated = BookStyles.Validate( style );
        return StyleTransactionAsync( book => BookStyles.Save( book, validated ), ct );
    }

    public Task DeleteStyleAsync( string id, CancellationToken ct = default )
        => StyleTransactionAsync( book => BookStyles.Delete( book, id ), ct );

    /// <summary>Lists the references a style replacement would change in the book or in one document, without changing anything.</summary>
    public StyleReplacementPreview PreviewStyleReplacement( string sourceId, string targetId, string? path )
        => StyleReplacement.Preview( Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst ),
            sourceId,
            targetId,
            path,
            Buffers.Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } ).Select( buffer => buffer.Path ),
            ChangeVersion );

    /// <summary>Replaces the previewed references as one undoable transaction after checking that the book did not change since.</summary>
    public Task ReplaceStyleAsync( StyleReplacementPreview preview, CancellationToken ct = default )
    {
        if ( preview.Version != ChangeVersion )
        {
            throw new BookOperationRefusedException( ErrorText.StyleUpdateTargetChanged );
        }

        return StyleTransactionAsync( book => StyleReplacement.Apply( book, preview ), ct );
    }

    /// <summary>Groups of styles that define the same tag with the same properties.</summary>
    public ImmutableArray<ImmutableArray<NamedStyle>> StyleMergeCandidates()
        => StyleMerge.Candidates( Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst ) );

    /// <summary>Previews merging the chosen styles into the survivor across the book, without changing anything.</summary>
    public StyleMergePreview PreviewStyleMerge( string survivorId, IReadOnlyCollection<string> mergedIds )
        => StyleMerge.Preview( Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst ),
            survivorId,
            mergedIds,
            Buffers.Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } ).Select( buffer => buffer.Path ),
            ChangeVersion );

    /// <summary>Merges the previewed styles as one undoable transaction after checking that the book did not change since.</summary>
    public Task MergeStylesAsync( StyleMergePreview preview, CancellationToken ct = default )
    {
        if ( preview.Version != ChangeVersion )
        {
            throw new BookOperationRefusedException( ErrorText.StyleUpdateTargetChanged );
        }

        return StyleTransactionAsync( book => StyleMerge.Apply( book, preview ), ct );
    }

    /// <summary>Compares a style library with the book's catalog without changing anything.</summary>
    public ImmutableArray<StyleImportEntry> PreviewStyleImport( StyleLibraryDocument library )
        => StyleLibraryImport.Preview( Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst ), library );

    /// <summary>Imports the chosen mapping as one undoable transaction and returns how many definitions it saved.</summary>
    public async Task<int> ImportStylesAsync( IReadOnlyList<( StyleImportEntry Entry, StyleImportAction Action )> mapping, CancellationToken ct = default )
    {
        var saved = 0;
        await StyleTransactionAsync( book => saved = StyleLibraryImport.Apply( book, mapping ), ct ).ConfigureAwait( false );
        return saved;
    }

    /// <summary>Renames a named style as one undoable revision transaction without changing its selector.</summary>
    public Task RenameStyleAsync( string id, string name, CancellationToken ct = default )
        => StyleTransactionAsync( book => BookStyles.Rename( book, id, name ), ct );

    /// <summary>Removes the approved unused styles as one undoable revision transaction.</summary>
    public Task RemoveUnusedStylesAsync( ImmutableArray<string> ids, bool acceptUncertain, CancellationToken ct = default )
        => StyleTransactionAsync( book => BookStyles.RemoveUnused( book, ids, acceptUncertain ), ct );

    /// <summary>Applies or manages one immutable theme as a revision transaction, retaining valid draft checkpoints.</summary>
    public Task ChangeBookThemeAsync( BookThemeChange change, CancellationToken ct = default )
    {
        var captured = change with
        {
            Theme = BookThemes.Validate( change.Theme )
        };
        return StyleTransactionAsync( book => BookThemes.Change( book, captured ), ct );
    }

    private Task StyleTransactionAsync( Action<Book> edit, CancellationToken ct ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        edit( book );
        return Task.CompletedTask;
    }, ErrorText.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );

    /// <summary>Commits a book palette as its own stylesheet, linked after the design, in one undoable transaction.</summary>
    public Task ApplyBookPaletteAsync( BookDesignPalette palette, CancellationToken ct = default ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        BookPalette.Apply( book, palette );
        return Task.CompletedTask;
    },
        ErrorText.TheBookChangedBeforeThePaletteWasApplied,
        ct );

    /// <summary>Removes the book's own palette so the applied design's colors apply again, in one undoable transaction.</summary>
    public Task UseDesignColorsAsync( CancellationToken ct = default ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        BookPalette.Remove( book );
        return Task.CompletedTask;
    },
        ErrorText.TheBookChangedBeforeThePaletteWasApplied,
        ct );

    /// <summary>Saves a custom palette in the book's catalog and applies it, as one undoable transaction.</summary>
    public Task SaveCustomPaletteAsync( BookDesignPalette palette, IEnumerable<string> reserved, CancellationToken ct = default )
    {
        var names = reserved.ToArray();
        return RevisionTransactionAsync( ( book, _ ) =>
        {
            BookPalette.SaveCustom( book, palette, names );
            BookPalette.Apply( book, palette );
            return Task.CompletedTask;
        },
            ErrorText.TheBookChangedBeforeThePaletteWasApplied,
            ct );
    }

    /// <summary>Restores the styling the book had before its first design, keeping every text edit, in one undoable transaction.</summary>
    public Task RestoreOriginalDesignAsync( CancellationToken ct = default ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        BookDesignOrigin.Restore( book );
        return Task.CompletedTask;
    },
        ErrorText.TheBookChangedBeforeThePaletteWasApplied,
        ct );
}
