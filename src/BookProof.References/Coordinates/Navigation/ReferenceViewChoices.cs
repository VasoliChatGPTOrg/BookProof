using System.Text.Json;

namespace Vipl.BookProof.References;

/// <summary>
/// The reader's view choices for canonical references that are saved with the project (#608, #686 "persisted status choice"): whether
/// the references at the caret are shown in the status bar. The choice is a module section of the project manifest and view state like
/// the displayed scan page: choosing is no Undo step and does not count as a change of the book, and it is written when the project is
/// saved. A project whose section this edition cannot read (a newer version or an unfamiliar shape) shows the default and keeps what it
/// holds.
/// </summary>
public static class ReferenceViewChoices
{
    private const string ModuleId = "References.View";
    private const int Version = 1;
    private const string StatusMember = "status";

    /// <summary>Whether the project asks for the canonical references at the caret in the status bar; off until chosen.</summary>
    public static bool StatusVisible( ReviewProject project )
    {
        ArgumentNullException.ThrowIfNull( project );
        return project.TryReadModule( ModuleId, Version, out var section ) && section is { Data.ValueKind: JsonValueKind.Object } &&
               section.Data.TryGetProperty( StatusMember, out var status ) && status.ValueKind == JsonValueKind.True;
    }

    /// <summary>Records the choice in the project; false when this edition cannot replace the project's section, which then stays as it is.</summary>
    public static bool ShowStatus( ReviewProject project, bool visible )
    {
        ArgumentNullException.ThrowIfNull( project );
        if ( !project.TryReadModule( ModuleId, Version, out var current ) )
            return false;

        var data = JsonElement.Parse( $$"""{"{{StatusMember}}":{{( visible ? "true" : "false" )}}}""" );
        return project.TryWriteModule( ModuleId, current?.Version ?? 0, new( Version, data ) );
    }
}
