using System.Diagnostics.CodeAnalysis;

namespace Vipl.BookProof.Core;

/// <summary>File-format identifiers shared by portable workspaces and print profiles.</summary>
public static class PortableIdentifier
{
    public const int MaximumLength = 64;

    public static bool IsValid( [ NotNullWhen( true ) ] string? id ) =>
        id is { Length: > 0 and <= MaximumLength } && id.All( character => char.IsAsciiLetterOrDigit( character ) || character is '-' or '_' );
}
