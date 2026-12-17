using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

public sealed record ParagraphSelection( BookSide Side, string Path, int Index, int Revision );

public static class ParagraphStyleEdits
{
    public static Task ApplyStyleAsync( this EditingSession session, ParagraphSelection selection, string styleId, CancellationToken ct = default )
    {
        session.CheckParagraphSelection( selection );
        var style = BookStyles.Catalog( session.Project.After! ).FirstOrDefault( s => s.Id == styleId ) ?? throw new InvalidDataException( StyleEngineErrors.TheNamedStyleNoLongerExists );
        return session.StyleTransactionAsync( book => BookStyles.Apply( book, selection.Path, selection.Index, style ), ct );
    }

    /// <summary>Aligns the selected paragraphs with a managed alignment class as one undoable transaction.</summary>
    public static Task AlignParagraphsAsync( this EditingSession session, ParagraphSelection selection, ImmutableArray<int> indices, string alignment, CancellationToken ct = default )
        => session.ApplyParagraphPropertiesAsync( selection, indices, new Dictionary<string, string>
        {
            [ CssProperties.TextAlign ] = alignment
        }, ct );

    /// <summary>Changes only the requested properties of the selected paragraphs, without changing their named styles.</summary>
    public static Task ApplyParagraphPropertiesAsync( this EditingSession session, ParagraphSelection selection, ImmutableArray<int> indices,
        IReadOnlyDictionary<string, string> properties, CancellationToken ct = default )
    {
        session.CheckParagraphSelection( selection );
        var inputs = DirectFormatting.ValidateProperties( properties );
        var profile = session.Project.Profile;
        return session.EditRevisionAsync( ( book, token ) => DirectFormatting.ParagraphsAsync( book, selection.Path, indices, inputs, profile, token ),
            StyleEngineErrors.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
    }

    /// <summary>Gives the selected paragraphs another paragraph tag as one undoable transaction.</summary>
    public static Task RetagParagraphsAsync( this EditingSession session, ParagraphSelection selection, ImmutableArray<int> indices, string tag, CancellationToken ct = default )
    {
        session.CheckParagraphSelection( selection );
        return session.StyleTransactionAsync( book => BookStyles.Retag( book, selection.Path, indices, tag ), ct );
    }

    /// <summary>Refuses a paragraph selection in the Original, in an older revision of its document or in an invalid draft.</summary>
    public static void CheckParagraphSelection( this EditingSession session, ParagraphSelection selection )
    {
        if ( selection.Side != BookSide.Revision )
        {
            throw new BookOperationRefusedException( ProjectsErrors.TheOriginalIsReadOnly );
        }

        var buffer = session.Open( selection.Side, selection.Path );
        if ( buffer.Revision != selection.Revision )
        {
            throw new BookOperationRefusedException( StyleEngineErrors.TheParagraphSelectionIsStaleSelectItAgain );
        }

        if ( buffer.Error is not null )
        {
            throw new InvalidDataException( StyleEngineErrors.FixTheXHTMLDraftBeforeApplyingAParagraphStyle );
        }
    }

    public static Task ModifyStyleAsync( this EditingSession session, NamedStyle style, CancellationToken ct = default )
    {
        var validated = BookStyles.Validate( style );
        return session.StyleTransactionAsync( book => BookStyles.Save( book, validated ), ct );
    }

    private static Task StyleTransactionAsync( this EditingSession session, Action<Book> edit, CancellationToken ct )
        => session.EditRevisionAsync( edit, StyleEngineErrors.TheDocumentChangedWhileApplyingTheStyleYourDrafts, ct );
}
