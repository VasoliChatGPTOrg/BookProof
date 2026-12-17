using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>What importing one library definition does to the book's catalog.</summary>
public enum StyleImportAction
{
    Add, Replace, Copy, Skip
}

/// <summary>
/// One library definition and its collision with the book: the existing style with the same identity, or another style
/// that already shows its name or uses its class. The default action keeps every existing definition.
/// </summary>
public sealed record StyleImportEntry( NamedStyle Style, NamedStyle? SameIdentity, NamedStyle? SameName, NamedStyle? SameClass )
{
    /// <summary>The actions the entry allows: a colliding definition can only be copied, skipped or, for its own identity, replace.</summary>
    public ImmutableArray<StyleImportAction> Actions => Collides
        ? CanReplace && SameName is null ? [ StyleImportAction.Copy, StyleImportAction.Replace, StyleImportAction.Skip ] : [ StyleImportAction.Copy, StyleImportAction.Skip ]
        : [ StyleImportAction.Add, StyleImportAction.Copy, StyleImportAction.Skip ];

    public bool Collides => SameIdentity is not null || SameName is not null || SameClass is not null;

    /// <summary>Replacing keeps the existing identity and class, so only a definition with the same identity can replace.</summary>
    public bool CanReplace => SameIdentity is not null;

    public StyleImportAction DefaultAction => Collides ? StyleImportAction.Copy : StyleImportAction.Add;
}

internal static class StyleLibraryImport
{
    private const int MaximumCopyNumber = 1000;

    internal static ImmutableArray<StyleImportEntry> Preview( Book book, StyleLibraryDocument library )
    {
        var catalog = BookStyles.Catalog( book );
        return [ .. library.Styles.Select( style => new StyleImportEntry( style,
            catalog.FirstOrDefault( existing => existing.Id == style.Id ),
            catalog.FirstOrDefault( existing => existing.Id != style.Id && string.Equals( BookStyles.DisplayName( existing ), BookStyles.DisplayName( style ), StringComparison.OrdinalIgnoreCase ) ),
            catalog.FirstOrDefault( existing => existing.Id != style.Id && existing.ClassName == style.ClassName ) ) ) ];
    }

    /// <summary>
    /// Saves every imported definition in one catalog write: additions keep their identity, replacements keep the existing
    /// identity and class, and copies get a new identity, class and unique name. Each action is validated before the write.
    /// </summary>
    internal static int Apply( Book book, IReadOnlyList<( StyleImportEntry Entry, StyleImportAction Action )> mapping )
    {
        var current = Preview( book, new( StyleLibrary.CurrentVersion, [ .. mapping.Select( pair => pair.Entry.Style ) ] ) );
        var names = BookStyles.Catalog( book ).Select( BookStyles.DisplayName ).ToHashSet( StringComparer.CurrentCultureIgnoreCase );
        List<NamedStyle> saved = [];
        foreach ( var ( ( entry, action ), now ) in mapping.Zip( current ) )
        {
            if ( !SameCollisions( now, entry ) )
            {
                throw new BookOperationRefusedException( StyleEngineErrors.StyleUpdateTargetChanged );
            }

            switch ( action )
            {
                case StyleImportAction.Skip:
                    continue;
                case StyleImportAction.Add when !entry.Collides && !entry.Style.Id.StartsWith( "class:", StringComparison.Ordinal ):
                    saved.Add( entry.Style );
                    break;
                case StyleImportAction.Replace when entry.CanReplace && entry.SameName is null:
                    saved.Add( entry.SameIdentity! with
                    {
                        Name = entry.Style.Name,
                        Tag = entry.Style.Tag,
                        Properties = new( entry.Style.Properties, StringComparer.Ordinal )
                    } );
                    break;
                case StyleImportAction.Copy:
                    var name = UniqueName( names, BookStyles.DisplayName( entry.Style ) );
                    saved.Add( BookStyles.CreateUserStyle( entry.Style, name ) with
                    {
                        Tag = entry.Style.Tag
                    } );
                    break;
                default:
                    throw new BookOperationRefusedException( ErrorText.Format( FormattingText.StyleImportActionNotAllowed, BookStyles.DisplayName( entry.Style ) ) );
            }

            names.Add( BookStyles.DisplayName( saved[ ^ 1 ] ) );
        }

        if ( saved.Count == 0 )
        {
            throw new BookOperationRefusedException( FormattingText.NoStylesChosenForImport );
        }

        BookStyles.SaveMany( book, saved );
        return saved.Count;
    }

    private static bool SameCollisions( StyleImportEntry first, StyleImportEntry second ) =>
        first.SameIdentity?.Id == second.SameIdentity?.Id && first.SameName?.Id == second.SameName?.Id && first.SameClass?.Id == second.SameClass?.Id;

    private static string UniqueName( HashSet<string> names, string name )
    {
        if ( !names.Contains( name ) )
            return name;
        for ( var number = 2; number < MaximumCopyNumber; number ++ )
        {
            var candidate = ErrorText.Format( FormattingText.ImportedStyleCopyName, name, number );
            if ( !names.Contains( candidate ) )
                return candidate;
        }

        throw new BookOperationRefusedException( ErrorText.Format( StyleEngineErrors.StyleNameAlreadyUsed, name ) );
    }
}
