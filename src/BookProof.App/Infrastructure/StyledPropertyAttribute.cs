namespace Vipl.BookProof.App.Infrastructure;

/// <summary>
/// Marks a partial property whose Avalonia styled-property field and accessors are generated at build time.
/// Without <paramref name="registeredBy"/> the declaring control registers the property; with it, the control adds
/// itself as an owner of the property of the same name that type registered, keeping one property identity.
/// Change handlers and layout invalidation stay in the control.
/// </summary>
[ AttributeUsage( AttributeTargets.Property, Inherited = false ) ]
internal sealed class StyledPropertyAttribute( Type? registeredBy = null ) : Attribute
{
    /// <summary>
    /// The type that registers the property. <c>StyledPropertyGenerator</c> in BookProof.Generators reads it from the
    /// constructor argument at build time; nothing reads it at run time.
    /// </summary>
    public Type? RegisteredBy { get; } = registeredBy;

    /// <summary>
    /// The name of a static property or constant of the declaring control that supplies the default value.
    /// <c>StyledPropertyGenerator</c> reads the named argument at build time; C# accepts a named attribute argument only
    /// for a property with both accessors.
    /// </summary>
    public string? DefaultMember { get; set; }
}
