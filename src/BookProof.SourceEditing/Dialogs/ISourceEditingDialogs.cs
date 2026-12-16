using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Creates the SourceEditing views and requests their typed results from the current platform.</summary>
public interface ISourceEditingDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<SourceCleanupPreview?> CleanupAsync( TOwner owner, string source ) =>
        ShowAsync<SourceCleanupPreview?>( owner, new SourceCleanupDialog( source ) );

    Task<string?> SourceTagAsync( TOwner owner, bool wrap ) =>
        ShowAsync<string?>( owner, new SourceTagDialog( wrap ) );

    Task<PasteMode?> PasteAsync( TOwner owner, SanitizedClipboard content ) =>
        ShowAsync<PasteMode?>( owner, new PasteDialog( content ) );

    Task<LanguageSetting?> LanguageAsync( TOwner owner, string path, SourceLanguageTarget target, bool canSet ) =>
        ShowAsync<LanguageSetting?>( owner, new LanguageDialog( path, target, canSet ) );

    Task<ImmutableArray<ElementAttribute>?> AttributesAsync( TOwner owner, AttributeDialogRequest request ) =>
        ShowAsync<ImmutableArray<ElementAttribute>?>( owner, new AttributesDialog( request ) );
}
