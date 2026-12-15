using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Preparation;

/// <summary>What a style operation does to the declarations of an element's style attribute.</summary>
public enum CssStyleOperationKind
{
    /// <summary>Declares a property with a value, replacing the element's own declaration of it.</summary>
    Set,

    /// <summary>Removes the element's own declaration of a property.</summary>
    Remove,

    /// <summary>Declares the value of one property under another name and removes the first.</summary>
    RenameProperty,

    /// <summary>Replaces one value of a property with another and leaves every other value alone.</summary>
    ReplaceValue
}

/// <summary>
/// One typed operation of a CSS transform rule on the style attribute of each element the rule selects.
/// <see cref="Value"/> is the value a Set declares or the value a ReplaceValue looks for; <see cref="Replacement"/> is
/// the new property name of a RenameProperty or the new value of a ReplaceValue.
/// </summary>
public sealed record CssStyleOperation( CssStyleOperationKind Kind, string Property, string Value = "", string Replacement = "", bool Important = false );

/// <summary>
/// Reads and writes style operations as one line of text, the way a rule editor shows them: declarations separated by
/// semicolons, where <c>color: red</c> sets, <c>remove color</c> removes, <c>rename margin-left to margin-inline-start</c>
/// renames and <c>replace font-family: Arial with Georgia</c> replaces a value. Nothing is evaluated or loaded: a value
/// that would fetch a remote resource or run code is refused.
/// </summary>
public static partial class CssStyleOperations
{
    /// <summary>The most operations one rule holds.</summary>
    public const int MaximumCount = 64;

    private const string RemoveWord = "remove", RenameWord = "rename", ReplaceWord = "replace", ToWord = " to ", WithWord = " with ";

    [ GeneratedRegex( "^(?:--[A-Za-z0-9_-]+|-?[A-Za-z_][A-Za-z0-9_-]*)$" ) ]
    private static partial Regex PropertyName();

    /// <summary>A url() that names a scheme or a host, an expression() or an at-rule: none of them belongs in a declared value.</summary>
    [ GeneratedRegex( @"url\(\s*['""]?\s*(?:[a-z][a-z0-9+.-]*:|//)|expression\s*\(|@import|[{}<>]", RegexOptions.IgnoreCase ) ]
    private static partial Regex UnsafeValue();

    private static bool IsPropertyName( string name ) => PropertyName().IsMatch( name );

    /// <summary>Whether a value can be declared: it is not empty, its quotes and parentheses close, and it loads and runs nothing.</summary>
    private static bool IsSafeValue( string value ) => value.Trim().Length > 0 && InlineStyle.IsBalanced( value ) && !UnsafeValue().IsMatch( value ) && !value.Contains( ';' );

    /// <summary>The operations a line of text states, in order, or null with the piece that cannot be read.</summary>
    public static ImmutableArray<CssStyleOperation>? Parse( string text, out string? unreadable )
    {
        ArgumentNullException.ThrowIfNull( text );
        var operations = ImmutableArray.CreateBuilder<CssStyleOperation>();
        foreach ( var piece in InlineStyle.SplitTopLevel( text, ';' ) )
        {
            if ( Read( piece ) is not { } operation || !IsValid( operation ) )
            {
                unreadable = piece;
                return null;
            }

            operations.Add( operation );
        }

        unreadable = null;
        return operations.ToImmutable();
    }

    public static string Format( IEnumerable<CssStyleOperation> operations ) => string.Join( "; ",
        operations.Select( operation => operation.Kind switch
    {
        CssStyleOperationKind.Remove => RemoveWord + " " + operation.Property,
        CssStyleOperationKind.RenameProperty => RenameWord + " " + operation.Property + ToWord + operation.Replacement,
        CssStyleOperationKind.ReplaceValue => ReplaceWord + " " + operation.Property + ": " + operation.Value + WithWord + operation.Replacement,
        _ => operation.Property + ": " + operation.Value + ( operation.Important ? " " + InlineStyle.ImportantMark : "" )
    } ) );

    /// <summary>Whether an operation names real properties and safe values for its kind.</summary>
    public static bool IsValid( CssStyleOperation? operation ) => operation is not null && Enum.IsDefined( operation.Kind ) && IsStated( operation.Property )
        && IsStated( operation.Value ) && IsStated( operation.Replacement ) && IsPropertyName( operation.Property ) && operation.Kind switch
        {
            CssStyleOperationKind.Set => IsSafeValue( operation.Value ),
            CssStyleOperationKind.RenameProperty => IsPropertyName( operation.Replacement ) && !InlineStyle.SameProperty( operation.Property, operation.Replacement ),
            CssStyleOperationKind.ReplaceValue => IsSafeValue( operation.Value ) && IsSafeValue( operation.Replacement ),
            _ => true
        };

    /// <summary>Whether a text of an operation is there at all; a rules file can leave one out, whatever the annotations promise.</summary>
    private static bool IsStated( [ NotNullWhen( true ) ] string? text ) => text is not null;

    private static CssStyleOperation? Read( string piece )
    {
        if ( Tail( piece, RemoveWord ) is { } removed )
            return new( CssStyleOperationKind.Remove, removed );
        if ( Tail( piece, RenameWord ) is { } renamed )
        {
            var to = renamed.IndexOf( ToWord, StringComparison.OrdinalIgnoreCase );
            return to < 0 ? null : new( CssStyleOperationKind.RenameProperty, renamed[ .. to ].Trim(), Replacement: renamed[ ( to + ToWord.Length ) .. ].Trim() );
        }

        if ( Tail( piece, ReplaceWord ) is { } replaced )
        {
            var colon = replaced.IndexOf( ':' );
            var with = replaced.LastIndexOf( WithWord, StringComparison.OrdinalIgnoreCase );
            return colon <= 0 || with < colon ? null
                : new( CssStyleOperationKind.ReplaceValue,
                    replaced[ .. colon ].Trim(),
                    replaced[ ( colon + 1 ) .. with ].Trim(),
                    replaced[ ( with + WithWord.Length ) .. ].Trim() );
        }

        var separator = piece.IndexOf( ':' );
        if ( separator <= 0 )
            return null;
        var ( value, important ) = InlineStyle.SplitImportance( piece[ ( separator + 1 ) .. ] );
        return new( CssStyleOperationKind.Set, piece[ .. separator ].Trim(), value, Important: important );
    }

    /// <summary>What follows a leading keyword and white space, or null when the piece does not start with the keyword as a word.</summary>
    private static string? Tail( string piece, string keyword ) =>
        piece.Length > keyword.Length && piece.StartsWith( keyword, StringComparison.OrdinalIgnoreCase ) && char.IsWhiteSpace( piece[ keyword.Length ] )
            ? piece[ keyword.Length .. ].Trim()
            : null;
}
