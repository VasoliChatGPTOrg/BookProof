using Vipl.BookProof.Projects;

namespace Vipl.BookProof.Ribbon;

/// <summary>Resolve session and active draft at refresh time. The window owns the name scope and routed buttons.</summary>
public sealed record PanelHost<TNames, TButton>( TNames Names, Func<string, string, string, TButton> Command,
    Func<EditingSession> Session, Func<SourceBuffer?> ActiveDraft );
