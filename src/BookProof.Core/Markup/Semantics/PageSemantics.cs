namespace Vipl.BookProof.Core.Markup;

/// <summary>Printed-page semantics shared by inspection, projection and source editing.</summary>
public static class PageSemantics
{
    public const string Type = "pagebreak";
    public const string Role = "doc-pagebreak";

    public static bool IsMarker( string? types, string? roles ) => NoteSemantics.HasType( types, Type ) || NoteSemantics.HasType( roles, Role );
}
