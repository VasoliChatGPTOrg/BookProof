using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Resources;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>
/// Issue #521 requires right-to-left, long-text and alias checks before any such translation exists, and an incomplete
/// language is refused. This gives a test process complete satellite assemblies of registered languages: every English entry
/// a third longer, in Hebrew letters for Hebrew and with accented vowels for Vulgar Latin, with its arguments and technical
/// words kept. .NET asks for them as for real satellites, so the product needs no hook and never ships them.
/// </summary>
public static partial class PseudoLanguage
{
    public const string RightToLeft = "he";
    public const string Alias = "it";
    public const string AliasTarget = "la-x-vulgar";

    /// <summary>A culture of no registered language, whose catalogs hold only every second entry.</summary>
    public const string Partial = "fy";

    /// <summary>The culture name of the Vulgar Latin catalogs, because .NET drops the private part of the tag.</summary>
    private const string AliasCatalog = "la-VULGAR";

    private const string Letters = "אבגדהוזחטיכלמנסעפצקרשת";
    private const string Vowels = "aeiouAEIOU";
    private const string Accented = "áéíóúÁÉÍÓÚ";
    private const double Growth = 0.35;
    private const string Extension = ".resources";
    private static bool _installed;

    /// <summary>A part of a text that stays: arguments, escaped braces, and words with capitals, digits or technical signs inside.</summary>
    [ GeneratedRegex( @"\{\{\w*\}\}|\{[^{}]*\}|\S*(?:[\d/\\.:=@#<>_+]\w|\p{Lu}{2})\S*" ) ]
    private static partial Regex Kept();

    /// <summary>Call before the application starts, so that no catalog has been looked for in vain yet.</summary>
    public static void Install()
    {
        if ( _installed )
            return;
        _installed = true;
        AssemblyLoadContext.Default.Resolving += static ( context, name ) => name.CultureName is RightToLeft or AliasCatalog or Partial
            && name.Name is { } satellite && satellite.StartsWith( "BookProof", StringComparison.Ordinal ) && satellite.EndsWith( Extension, StringComparison.Ordinal )
            ? Loaded( context, context.LoadFromAssemblyName( new( satellite[ .. ^ Extension.Length ] ) ), name ) : null;
    }

    [ UnconditionalSuppressMessage( "Trimming", "IL2026:RequiresUnreferencedCode", Justification = "The satellite written here holds resources and no code, and the test executable is never trimmed." ) ]
    private static Assembly Loaded( AssemblyLoadContext context, Assembly neutral, AssemblyName name ) => context.LoadFromStream( Satellite( neutral, name ) );

    /// <summary>The pseudo text of an English entry.</summary>
    public static string Translate( string english, string culture )
    {
        var text = new StringBuilder();
        var position = 0;
        foreach ( Match kept in Kept().Matches( english ) )
        {
            text.Append( Converted( english[ position .. kept.Index ], culture ) );
            text.Append( culture == RightToLeft && kept.Value.StartsWith( '{' ) && !kept.Value.StartsWith( "{{", StringComparison.Ordinal ) ? $"\u2068{kept.Value}\u2069" : kept.Value );
            position = kept.Index + kept.Length;
        }
        text.Append( Converted( english[ position .. ], culture ) );
        var words = english.Split( ' ' ).Where( word => word.All( char.IsAsciiLetter ) && word.Length > 1 ).ToArray();
        for ( var ( added, index ) = ( 0, 0 ); words.Length > 0 && added < english.Length * Growth; added += words[ index % words.Length ].Length + 1, index ++ )
        {
            text.Append( ' ' ).Append( Converted( words[ index % words.Length ].ToLowerInvariant(), culture ) );
        }
        return text.ToString();
    }

    private static string Converted( string text, string culture ) => culture == RightToLeft
        ? string.Concat( text.Select( letter => char.IsAsciiLetter( letter ) ? Letters[ ( char.ToLowerInvariant( letter ) - 'a' ) % Letters.Length ] : letter ) )
        : string.Concat( text.Select( letter => Vowels.IndexOf( letter ) is var vowel and >= 0 ? Accented[ vowel ] : letter ) );

    /// <summary>An assembly without code that holds the translated resources of <paramref name="neutral"/>, as the compiler writes a satellite.</summary>
    private static MemoryStream Satellite( Assembly neutral, AssemblyName name )
    {
        var metadata = new MetadataBuilder();
        var resources = new BlobBuilder();
        metadata.AddModule( 0, metadata.GetOrAddString( name.Name + ".dll" ), metadata.GetOrAddGuid( Guid.NewGuid() ), default, default );
        metadata.AddAssembly( metadata.GetOrAddString( name.Name! ), neutral.GetName().Version!, metadata.GetOrAddString( name.CultureName! ), default, 0, AssemblyHashAlgorithm.None );
        metadata.AddTypeDefinition( default, default, metadata.GetOrAddString( "<Module>" ), default, MetadataTokens.FieldDefinitionHandle( 1 ), MetadataTokens.MethodDefinitionHandle( 1 ) );
        foreach ( var resource in neutral.GetManifestResourceNames().Where( resource => resource.EndsWith( "Text" + Extension, StringComparison.Ordinal ) || resource.EndsWith( "Errors" + Extension, StringComparison.Ordinal ) ) )
        {
            var translated = Translated( neutral.GetManifestResourceStream( resource )!, name.CultureName! );
            metadata.AddManifestResource( ManifestResourceAttributes.Public, metadata.GetOrAddString( $"{resource[ .. ^ Extension.Length ]}.{name.CultureName}{Extension}" ), default, ( uint ) resources.Count );
            resources.WriteInt32( translated.Length );
            resources.WriteBytes( translated );
            resources.Align( 8 );
        }
        var image = new BlobBuilder();
        new ManagedPEBuilder( PEHeaderBuilder.CreateLibraryHeader(), new( metadata ), new(), managedResources: resources ).Serialize( image );
        return new( image.ToArray() );
    }

    private static byte[] Translated( Stream english, string culture )
    {
        var translated = new MemoryStream();
        using ( var writer = new ResourceWriter( translated ) )
        {
            using ( var reader = new ResourceReader( english ) )
            {
                foreach ( DictionaryEntry entry in reader.Cast<DictionaryEntry>().Where( ( _, index ) => culture != Partial || index % 2 == 0 ) )
                {
                    writer.AddResource( ( string ) entry.Key, Translate( ( string ) entry.Value!, culture ) );
                }
            }
        }
        return translated.ToArray();
    }
}
