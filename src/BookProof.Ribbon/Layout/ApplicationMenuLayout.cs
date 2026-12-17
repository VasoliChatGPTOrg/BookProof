using System.Collections.Immutable;

namespace Vipl.BookProof.Ribbon;

public sealed class ApplicationMenuLayout : IApplicationMenu
{
    public const string Settings = ApplicationMenuSection.Settings;
    private readonly ILookup<string, MenuPlacement> _placements;

    public ImmutableArray<ApplicationMenuSection> Sections { get; }

    public ApplicationMenuLayout( IEnumerable<ApplicationMenuSection> sections, IEnumerable<MenuPlacement> placements,
        IReadOnlySet<string> commands, Func<string, string> invalidRegistration )
    {
        var headers = sections.ToArray();
        var sectionIds = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var section in headers )
        {
            if ( string.IsNullOrWhiteSpace( section.Id ) || section.Id == Settings || !sectionIds.Add( section.Id ) )
            {
                throw new InvalidOperationException( invalidRegistration( section.Id ) );
            }
        }

        var keys = new HashSet<( string Section, string Command )>();
        var entries = new List<MenuPlacement>();
        foreach ( var item in placements )
        {
            if ( string.IsNullOrWhiteSpace( item.Section ) || string.IsNullOrWhiteSpace( item.Command ) ||
                item is { Section: Settings, Command: Settings } || !keys.Add( ( item.Section, item.Command ) ) )
            {
                throw new InvalidOperationException( invalidRegistration( item.Section ) );
            }
            if ( ( sectionIds.Contains( item.Section ) || item.Section == Settings ) &&
                ( commands.Contains( item.Command ) || item.Command == Settings ) )
            {
                entries.Add( item );
            }
        }

        // Omitted settings providers must not leave an empty submenu or a stranded section heading.
        if ( entries.All( item => item.Section != Settings ) )
        {
            entries.RemoveAll( item => item.Command == Settings );
        }
        _placements = entries.OrderBy( item => item.Order )
            .ThenBy( item => item.Command, StringComparer.Ordinal )
            .ToLookup( item => item.Section, StringComparer.Ordinal );
        Sections = [ .. headers.Where( section => _placements.Contains( section.Id ) )
            .OrderBy( section => section.Order )
            .ThenBy( section => section.Id, StringComparer.Ordinal ) ];
    }

    public IEnumerable<MenuPlacement> Commands( string section ) => _placements[ section ];
}
