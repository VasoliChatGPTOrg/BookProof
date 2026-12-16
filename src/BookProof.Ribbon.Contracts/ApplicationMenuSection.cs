using System.Collections.Immutable;

namespace Vipl.BookProof.Ribbon;

/// <summary>A heading in the application menu. Its invariant identity is independent of the display language.</summary>
public sealed record ApplicationMenuSection( string Id, int Order, Func<string> Caption )
{
    public const string Settings = "settings";
}

/// <summary>One placement of an existing command in a named section or inside Settings.</summary>
public sealed record MenuPlacement( string Section, string Command, int Order, Func<string> Label );

/// <summary>UI-independent workspaces receive the active catalog when the host builds the menu.</summary>
public delegate MenuPlacement MenuPlacementFactory( Func<string, string> text );

/// <summary>The edition's ordered and validated command placements, independent of its menu renderer.</summary>
public interface IApplicationMenu
{
    ImmutableArray<ApplicationMenuSection> Sections { get; }

    IEnumerable<MenuPlacement> Commands( string section );
}
