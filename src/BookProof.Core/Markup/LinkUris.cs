namespace Vipl.BookProof.Core.Markup;

/// <summary>URI scheme rules shared by link editing and executable-reference inspection.</summary>
public static class LinkUris
{
    public static bool IsExecutable( string reference ) => Scheme( reference ) is "javascript" or "vbscript";

    public static bool IsAllowedExternal( string reference ) => Scheme( reference ) is "http" or "https" or "mailto" or "tel";

    private static string? Scheme( string reference )
    {
        var normalized = string.Concat( reference.Where( character => !char.IsControl( character ) ) ).Trim();
        var separator = normalized.IndexOf( ':' );
        if ( separator <= 0 || normalized[ .. separator ].Any( character => !char.IsAsciiLetterOrDigit( character ) && character is not '+' and not '-' and not '.' ) )
            return null;
        return normalized[ .. separator ].ToLowerInvariant();
    }
}
