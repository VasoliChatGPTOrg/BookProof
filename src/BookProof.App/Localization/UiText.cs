using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace BookProof.App.Localization;

internal static partial class UiText
{
    internal static ResourceManager Resources { get; } = new( "BookProof.App.Localization.UiText", typeof( UiText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) => Resources.GetString( key, CultureInfo.CurrentUICulture )
        ?? throw new MissingManifestResourceException( key );

    /// <summary>Formats a catalog template, presenting domain enums by their localized captions instead of invariant names.</summary>
    internal static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, [ .. arguments.Select( Present ) ] );

    internal static string Caption( BookSide side ) => side == BookSide.Original ? Original : Revision;

    internal static string Caption( EditorView view ) => view switch
    {
        EditorView.Code => Code,
        EditorView.Split => Split,
        _ => Design
    };

    internal static string Caption( ChangeKind kind ) => kind switch
    {
        ChangeKind.Added => ChangeAdded,
        ChangeKind.Removed => ChangeRemoved,
        _ => ChangeChanged
    };

    private static object? Present( object? argument ) => argument switch
    {
        BookSide side => Caption( side ),
        EditorView view => Caption( view ),
        ChangeKind kind => Caption( kind ),
        _ => argument
    };
}
