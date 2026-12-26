namespace Vipl.BookProof.Markup;

/// <summary>URI scheme rules shared by link editing and executable-reference inspection.</summary>
public static class LinkUris
{
    /// <summary>The scheme of a reference that holds its content itself.</summary>
    public const string DataScheme = "data";

    public static bool IsExecutable( string reference ) => Scheme( reference ) is "javascript" or "vbscript";

    public static bool IsAllowedExternal( string reference ) => Scheme( reference ) is "http" or "https" or "mailto" or "tel";

    /// <summary>The lowercase scheme a reference starts with, or null for a path or a fragment.</summary>
    public static string? Scheme( string reference )
    {
        var normalized = string.Concat( reference.Where( character => !char.IsControl( character ) ) ).Trim();
        var separator = normalized.IndexOf( ':' );
        if ( separator <= 0 || normalized[ .. separator ].Any( character => !char.IsAsciiLetterOrDigit( character ) && character is not '+' and not '-' and not '.' ) )
            return null;
        return normalized[ .. separator ].ToLowerInvariant();
    }
}
