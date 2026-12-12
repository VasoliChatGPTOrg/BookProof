using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Modules;

/// <summary>Validates a composed command catalog before any workspace creates its controls.</summary>
public static class CommandCatalog
{
    internal static string RequireId( string id ) => string.IsNullOrWhiteSpace( id )
        ? throw new InvalidOperationException( ModuleText.CommandIdRequired )
        : id;

    /// <summary>The host's shortcut type defines equality, including key, modifiers and scope.</summary>
    public static void VerifyDefinitions<TShortcut>( IReadOnlyList<ICommandDeclaration> definitions, IEnumerable<TShortcut> shortcuts ) where TShortcut : notnull
    {
        var repeated = Repeated( definitions.Select( definition => RequireId( definition.Id ) ) ).Concat( Repeated( shortcuts ) ).ToArray();
        if ( repeated.Length > 0 )
        {
            throw ModuleText.Invalid( ModuleText.CommandDefinitionsRepeatAnIdOrShortcut, string.Join( ", ", repeated ) );
        }
    }

    /// <summary>A command may appear on several surfaces, at most once on each.</summary>
    public static void VerifyPlacements<TSurface>( IReadOnlyList<ICommandDeclaration> definitions, IEnumerable<( TSurface Surface, string Id )> placements ) where TSurface : struct, Enum
    {
        var ids = definitions.Select( definition => RequireId( definition.Id ) ).ToHashSet( StringComparer.Ordinal );
        var seen = new HashSet<( TSurface Surface, string Id )>();
        foreach ( var placement in placements )
        {
            if ( !Enum.IsDefined( placement.Surface ) || !ids.Contains( placement.Id ) )
            {
                throw ModuleText.Invalid( ModuleText.ModuleCommandPlacementInvalid, placement.Id, placement.Surface );
            }
            if ( !seen.Add( placement ) )
            {
                throw ModuleText.Invalid( ModuleText.ModuleCommandPlacementDuplicate, placement.Id, placement.Surface );
            }
        }
    }

    private static IEnumerable<string> Repeated<TKey>( IEnumerable<TKey> keys ) where TKey : notnull => keys
        .GroupBy( key => key )
        .Where( group => group.Count() > 1 )
        .Select( group => $"{group.Key}" );
}
