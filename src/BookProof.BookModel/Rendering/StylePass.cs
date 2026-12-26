using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Dom;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// Computed styles for one pass over documents that do not change meanwhile, such as drawing a chapter or reading its text (#62).
/// <see cref="CssEnvironment.ComputedStyle"/> looks through the whole document for its style sheets and computes every ancestor again for each
/// element. A pass does both once and gives the same styles.
/// </summary>
public sealed class StylePass
{
    private readonly Dictionary<IDocument, IStyleCollection> _rules = [];

    /// <summary>The styles of the elements that other elements inherit from; null for one that cannot be computed.</summary>
    private readonly Dictionary<IElement, ICssStyleDeclaration?> _parents = [];

    /// <summary>The element's computed style, or null when it or the style of an ancestor cannot be computed.</summary>
    public ICssStyleDeclaration? ComputedStyle( IElement element )
    {
        if ( element.Owner is not { DefaultView: { } window } document )
            return null;
        if ( !_rules.TryGetValue( document, out var rules ) )
        {
            _rules[ document ] = rules = window.GetStyleCollection( document.Context.GetService<IRenderDevice>() ?? new DefaultRenderDevice() );
        }

        Stack<IElement> unknown = new();
        var ancestor = element.ParentElement;
        ICssStyleDeclaration? inherited = null;
        for ( ; ancestor is not null && !_parents.TryGetValue( ancestor, out inherited ); ancestor = ancestor.ParentElement )
        {
            unknown.Push( ancestor );
        }

        var isRoot = ancestor is null;
        while ( unknown.TryPop( out var parent ) )
        {
            _parents[ parent ] = inherited = Compute( parent );
            isRoot = false;
        }

        return Compute( element );

        ICssStyleDeclaration? Compute( IElement current )
        {
            try
            {
                return isRoot ? rules.ComputeDeclarations( current ) : inherited is null ? null : rules.ComputeDeclarationsWithParent( current, inherited );
            }
            catch ( ArgumentException )
            {
                return null;
            }
        }
    }
}
