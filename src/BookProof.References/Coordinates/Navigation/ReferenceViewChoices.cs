using System.Text.Json;

namespace Vipl.BookProof.References;

/// <summary>
/// The reader's view choices for canonical references that are saved with the project (#608, #686 "persisted status choice"): whether
/// the references at the caret are shown in the status bar, and whether the labels are drawn beside the text in Code and Design (#686
/// "inline Design/Code markers"). The choices are a module section of the project manifest and view state like the displayed scan
/// page: choosing is no Undo step and does not count as a change of the book, and it is written when the project is saved. A project
/// whose section this edition cannot read (a newer version or an unfamiliar shape) shows the defaults and keeps what it holds.
/// </summary>
public static class ReferenceViewChoices
{
    private const string ModuleId = "References.View";
    private const int Version = 1;
    private const string StatusMember = "status";
    private const string InlineMember = "inline";

    /// <summary>Whether the project asks for the canonical references at the caret in the status bar; off until chosen.</summary>
    public static bool StatusVisible( ReviewProject project ) => Chosen( project, StatusMember );

    /// <summary>Whether the project asks for the canonical labels drawn beside the text in Code and Design; off until chosen.</summary>
    public static bool InlineVisible( ReviewProject project ) => Chosen( project, InlineMember );

    /// <summary>Records the choice in the project; false when this edition cannot replace the project's section, which then stays as it is.</summary>
    public static bool ShowStatus( ReviewProject project, bool visible ) => Choose( project, visible, InlineVisible( project ) );

    /// <summary>Records the choice in the project; false when this edition cannot replace the project's section, which then stays as it is.</summary>
    public static bool ShowInline( ReviewProject project, bool visible ) => Choose( project, StatusVisible( project ), visible );

    private static bool Chosen( ReviewProject project, string member )
    {
        ArgumentNullException.ThrowIfNull( project );
        return project.TryReadModule( ModuleId, Version, out var section ) && section is { Data.ValueKind: JsonValueKind.Object } &&
               section.Data.TryGetProperty( member, out var choice ) && choice.ValueKind == JsonValueKind.True;
    }

    /// <summary>Writes both choices, so recording one keeps the other. A section without the inline member (#686, earlier) reads as off.</summary>
    private static bool Choose( ReviewProject project, bool status, bool inline )
    {
        if ( !project.TryReadModule( ModuleId, Version, out var current ) )
            return false;

        var data = JsonElement.Parse( $$"""{"{{StatusMember}}":{{Json( status )}},"{{InlineMember}}":{{Json( inline )}}}""" );
        return project.TryWriteModule( ModuleId, current?.Version ?? 0, new( Version, data ) );

        static string Json( bool value ) => value ? "true" : "false";
    }
}
