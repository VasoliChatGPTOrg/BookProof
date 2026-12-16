namespace Vipl.BookProof.RichContent;

/// <summary>Creates the RichContent views and requests their typed results from the current platform.</summary>
public interface IRichContentDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    ImageFiles Images { get; }

    Task<ImageDialogChoice?> ImageAsync( TOwner owner, ImageDialogRequest request ) =>
        ShowAsync<ImageDialogChoice?>( owner, new SourceImageDialog( Images, request ) );

    Task<LinkEdit?> LinkAsync( TOwner owner, LinkDialogRequest request ) =>
        ShowAsync<LinkEdit?>( owner, new SourceLinkDialog( request ) );

    Task<TableEdit?> TableAsync( TOwner owner, SourceTableTarget target, TableOperation initial ) =>
        ShowAsync<TableEdit?>( owner, new SourceTableDialog( target, initial ) );

    Task<FootnoteEdit?> FootnoteAsync( TOwner owner, SourceFootnoteTarget target, bool canSet ) =>
        ShowAsync<FootnoteEdit?>( owner, new FootnoteDialog( target, canSet ) );

    Task<PageMarkerEdit?> PageMarkerAsync( TOwner owner, SourcePageMarkerTarget target, bool canSet ) =>
        ShowAsync<PageMarkerEdit?>( owner, new PageMarkerDialog( target, canSet ) );

    /// <summary>The reference keys excluded from renumbering, or null when cancelled.</summary>
    Task<ImmutableHashSet<string>?> FootnoteNumberingAsync( TOwner owner, Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview ) =>
        ShowAsync<ImmutableHashSet<string>?>( owner, new FootnoteNumberingDialog( preview ) );

    /// <summary>The confirmed index term, or null when cancelled.</summary>
    Task<string?> IndexEntryAsync( TOwner owner, SourceIndexTarget target ) =>
        ShowAsync<string?>( owner, new IndexEntryDialog( target ) );

    /// <summary>The chosen cross-reference link, or null when cancelled.</summary>
    Task<string?> CrossReferenceAsync( TOwner owner, IReadOnlyList<CrossReferenceTarget> targets ) =>
        ShowAsync<string?>( owner, new CrossReferenceDialog( targets ) );

    /// <summary>Whether the first copied row becomes headers, or null when the table is not inserted.</summary>
    Task<bool?> ClipboardTableAsync( TOwner owner, ClipboardTable table ) =>
        ShowAsync<bool?>( owner, new ClipboardTableDialog( table ) );

    Task<string?> AnchorAsync( TOwner owner, string path, ImmutableHashSet<string> usedIds, string suggested ) =>
        ShowAsync<string?>( owner, new AnchorDialog( path, usedIds, suggested ) );
}
