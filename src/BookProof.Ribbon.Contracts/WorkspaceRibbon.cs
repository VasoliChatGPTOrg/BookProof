using System.Collections.Immutable;

namespace Vipl.BookProof.Ribbon;

/// <summary>A workspace can contribute a page and its ordered groups without taking a dependency on the renderer.</summary>
public sealed record WorkspaceRibbon( RibbonPage Page, params ImmutableArray<RibbonSection> Sections );

/// <summary>Bind shared captions to the host catalog. Resolve the current language each time a control is created.</summary>
public delegate WorkspaceRibbon WorkspaceRibbonFactory( Func<string, string> text );
