using System.Collections.Immutable;

namespace Vipl.BookProof.UI.Controls;

/// <summary>The Styles tab gallery and the Home quick gallery of one style catalog, with every command control they hold.</summary>
public sealed record StyleGalleryPresentation( Control Content, Control Quick, ImmutableArray<( string Id, Control Control )> Commands );
