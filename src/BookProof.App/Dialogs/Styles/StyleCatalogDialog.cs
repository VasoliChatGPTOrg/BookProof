namespace BookProof.App.Dialogs;

/// <summary>The book's styles a style dialog chooses from, and the style selected in the window.</summary>
internal sealed record StyleCatalogRequest( IReadOnlyList<NamedStyle> Styles, string? SelectedStyleId );

/// <summary>Shared choices and preview wording of the dialogs that move style references.</summary>
internal abstract class StyleCatalogDialog : StudioDialog
{
    protected static DialogOption<NamedStyle>[] StyleOptions( StyleCatalogRequest request ) =>
        [ .. request.Styles.Select( style => new DialogOption<NamedStyle>( style, BookStyles.DisplayName( style ) ) ) ];

    /// <summary>The preview line: the drafts that block the change, or the change's summary.</summary>
    protected static string PreviewStatus( ImmutableArray<string> draftConflicts, string summary ) => draftConflicts.IsEmpty
        ? summary
        : Core.Localization.ErrorText.Format( Core.Localization.ErrorText.StyleReplacementBlockedByDrafts, string.Join( ", ", draftConflicts ) );
}
