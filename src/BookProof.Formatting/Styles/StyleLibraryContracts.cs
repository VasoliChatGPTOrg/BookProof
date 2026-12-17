using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting;

/// <summary>The book's styles a style dialog chooses from, and the style selected in the workspace.</summary>
public sealed record StyleCatalogRequest( IReadOnlyList<NamedStyle> Styles, string? SelectedStyleId );

/// <summary>What the editor knows about the book: its fonts, and how many elements use the style being edited.</summary>
public sealed record StyleEditorContext( Book? Book = null, int? Uses = null );

/// <summary>The styles and scope of a confirmed replacement; a null path means the entire book.</summary>
public sealed record StyleReplacementChoice( string SourceId, string TargetId, string? Path );

/// <summary>The surviving style and the styles merged into it.</summary>
public sealed record StyleMergeChoice( string SurvivorId, ImmutableArray<string> MergedIds );

/// <summary>The styles approved for removal, and whether the user accepted that uncertain resources may still use them.</summary>
public sealed record UnusedStyleRemoval( ImmutableArray<string> Ids, bool AcceptUncertain );

/// <summary>The saved book themes and the theme the book has now.</summary>
public sealed record BookThemeRequest( ImmutableArray<BookTheme> Themes, BookTheme Current );

/// <summary>
/// The questions the style library asks its user. Every answer is the user's choice, or <see langword="null"/> when
/// the user cancelled; a dialog changes nothing itself.
/// </summary>
public interface IStyleLibraryDialogs
{
    Task<StyleUse?> UsageAsync( string? title, IReadOnlyList<StyleUsageEntry> usage, string selectedStyleId );

    Task<StyleInventoryChoice?> InventoryAsync( StyleInventoryRequest request );

    Task<NamedStyle?> EditAsync( NamedStyle style, bool create, StyleEditorContext context );

    Task<string?> RenameAsync( NamedStyle style );

    Task<StyleReplacementChoice?> ReplaceAsync( StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview );

    Task<StyleMergeChoice?> MergeAsync( StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates,
        Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview );

    Task<ImmutableArray<string>?> ExportAsync( IReadOnlyList<NamedStyle> styles );

    Task<ImmutableArray<StyleImportAction>?> ImportAsync( ImmutableArray<StyleImportEntry> entries );

    Task<UnusedStyleRemoval?> RemoveUnusedAsync( UnusedStyles unused );

    Task<BookThemeChange?> ThemesAsync( BookThemeRequest request );
}

/// <summary>
/// What the style library needs from the workspace that hosts it beyond a style target: the selected style, the edit
/// queue, and the files it reads and writes. The host owns the windows, the pickers and the write guard.
/// </summary>
public interface IStyleLibraryHost : IStyleTargetHost
{
    Task NavigateAsync( DocumentLocation location );

    string SelectedStyleId { get; set; }

    /// <summary>The path of the active document when it is on the revision side.</summary>
    string? ActiveRevisionPath { get; }

    /// <summary>
    /// Runs a workflow that changes sources. The host runs one at a time and the newest wins: a superseded workflow's
    /// ticket stops being current and its token is cancelled.
    /// </summary>
    Task RunAsync( Func<LatestOperation.Ticket, Task> workflow );

    Task<string?> PickLibraryAsync( string title );

    Task<string?> SaveLibraryPathAsync();

    Task<string> ReadLibraryAsync( string path, CancellationToken cancellation );

    /// <summary>Writes the library under the host's write guard and reports <paramref name="written"/> when it succeeded.</summary>
    Task WriteLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, string written );
}
