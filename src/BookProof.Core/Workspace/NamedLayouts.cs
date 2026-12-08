namespace Vipl.BookProof.Core;

/// <summary>
/// A workspace arrangement a person saved under a name: the kind of workspace it arranges and its panels, sizes and
/// source views. It holds no document content and is kept with the person's preferences, not with a project.
/// </summary>
public sealed class NamedWorkspaceLayout
{
    public string Name { get; init; } = "";
    public WorkspaceLayoutKind Kind { get; init; }
    public WorkspaceLayoutPreset Preset { get; init; } = new();
}

/// <summary>Why a name cannot be given to a saved layout.</summary>
public enum LayoutNameProblem
{
    None, Empty, TooLong, Reserved, Taken
}

/// <summary>
/// The rules of the saved layout list. Names are compared without case, the built-in layout names are reserved, and
/// every change returns a new list so a failed write leaves the previous one intact.
/// </summary>
public static class NamedLayouts
{
    public const int MaximumNameLength = 60;
    public const int MaximumCount = 32;

    /// <summary>Reads a stored list defensively: unusable entries are dropped, later duplicates lose, presets are normalized.</summary>
    public static ImmutableArray<NamedWorkspaceLayout> Normalize( IEnumerable<NamedWorkspaceLayout>? saved, IEnumerable<string> reserved )
    {
        var taken = new HashSet<string>( reserved, StringComparer.OrdinalIgnoreCase );
        var layouts = ImmutableArray.CreateBuilder<NamedWorkspaceLayout>();
        foreach ( var layout in saved ?? [] )
        {
            var name = layout.Name.Trim();
            if ( name.Length is 0 or > MaximumNameLength || !Enum.IsDefined( layout.Kind ) || !taken.Add( name ) || layouts.Count == MaximumCount )
                continue;
            layouts.Add( new()
            {
                Name = name,
                Kind = layout.Kind,
                Preset = WorkspaceLayouts.Normalize( layout.Preset, layout.Kind )
            } );
        }
        return layouts.ToImmutable();
    }

    /// <summary>Checks a name for a new layout, or for the layout currently called <paramref name="renaming"/>.</summary>
    public static LayoutNameProblem Check( IReadOnlyList<NamedWorkspaceLayout> layouts, IEnumerable<string> reserved, string? name, string? renaming = null )
    {
        var wanted = name?.Trim() ?? "";
        switch ( wanted.Length )
        {
            case 0:
                return LayoutNameProblem.Empty;

            case > MaximumNameLength:
                return LayoutNameProblem.TooLong;
        }

        if ( reserved.Contains( wanted, StringComparer.OrdinalIgnoreCase ) )
            return LayoutNameProblem.Reserved;
        return layouts.Any( layout => Same( layout.Name, wanted ) && !Same( layout.Name, renaming ) ) ? LayoutNameProblem.Taken : LayoutNameProblem.None;
    }

    /// <summary>Adds a layout, or replaces the one that already has the name; the newest layout is listed first.</summary>
    public static ImmutableArray<NamedWorkspaceLayout> Save( IReadOnlyList<NamedWorkspaceLayout> layouts, string name, WorkspaceLayoutKind kind, WorkspaceLayoutPreset preset )
    {
        var saved = new NamedWorkspaceLayout
        {
            Name = name.Trim(),
            Kind = kind,
            Preset = preset
        };
        return [ saved, .. layouts.Where( layout => !Same( layout.Name, saved.Name ) ).Take( MaximumCount - 1 ) ];
    }

    public static ImmutableArray<NamedWorkspaceLayout> Rename( IReadOnlyList<NamedWorkspaceLayout> layouts, string name, string renamed ) =>
        [ .. layouts.Select( layout => Same( layout.Name, name ) ? Copy( layout, renamed.Trim() ) : layout ) ];

    /// <summary>Copies a layout under the first free "name (n)".</summary>
    public static ImmutableArray<NamedWorkspaceLayout> Duplicate( IReadOnlyList<NamedWorkspaceLayout> layouts, IEnumerable<string> reserved, string name )
    {
        if ( layouts.FirstOrDefault( layout => Same( layout.Name, name ) ) is not { } source || layouts.Count >= MaximumCount )
            return [ .. layouts ];
        var taken = reserved.ToArray();
        for ( var number = 2; ; number ++ )
        {
            var suffix = $" ({number})";
            var candidate = source.Name[ .. Math.Min( source.Name.Length, MaximumNameLength - suffix.Length ) ] + suffix;
            if ( Check( layouts, taken, candidate ) == LayoutNameProblem.None )
                return [ .. layouts.SelectMany( layout => ReferenceEquals( layout, source ) ? new[] { layout, Copy( layout, candidate ) } : [ layout ] ) ];
        }
    }

    public static ImmutableArray<NamedWorkspaceLayout> Delete( IReadOnlyList<NamedWorkspaceLayout> layouts, string name ) =>
        [ .. layouts.Where( layout => !Same( layout.Name, name ) ) ];

    public static NamedWorkspaceLayout? Find( IReadOnlyList<NamedWorkspaceLayout> layouts, string name ) => layouts.FirstOrDefault( layout => Same( layout.Name, name ) );

    private static bool Same( string left, string? right ) => string.Equals( left, right?.Trim(), StringComparison.OrdinalIgnoreCase );

    private static NamedWorkspaceLayout Copy( NamedWorkspaceLayout layout, string name ) => new()
    {
        Name = name,
        Kind = layout.Kind,
        Preset = layout.Preset
    };
}
