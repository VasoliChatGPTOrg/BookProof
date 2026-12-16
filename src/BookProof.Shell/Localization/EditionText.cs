using System.Globalization;
using System.Resources;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell.Localization;

/// <summary>Resolve runtime keys in the selected edition. Cache catalogs, never the language or the translated result.</summary>
public sealed class EditionText( Func<IEnumerable<IBookProofModule>> modules )
{
    // Creating a module may itself read a shared label, so resolve shared controls before collecting catalogs.
    private ResourceManager[] Catalogs => field ??= [ .. modules().OfType<ILocalizedModule>().Select( module => module.Texts ) ];

    public string Lookup( string key ) => ControlsText.Resources.GetString( key, CultureInfo.CurrentUICulture )
        ?? Catalogs.Select( catalog => catalog.GetString( key, CultureInfo.CurrentUICulture ) ).FirstOrDefault( text => text is not null )
        ?? throw new MissingManifestResourceException( key );
}
