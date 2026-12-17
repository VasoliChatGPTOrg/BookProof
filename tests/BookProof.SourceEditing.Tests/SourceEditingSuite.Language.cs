using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #621, #654. Keep the source exclusion check on the generated serialization contract.
    [ JsonSerializable( typeof( SourceLanguageTarget ) ) ]
    private sealed partial class LanguageJson : JsonSerializerContext;
    // Issue #176 (EDIT-14): element language changes only the element; this protects IDs, references, comments,
    // bytes and an exact Unicode selection while the inherited language is kept.
    [ Fact( DisplayName = "Element language patches preserve IDs references comments bytes and exact Unicode selection while retaining inherited language" ) ]
    public void PreservesElementReferences()
    {
        const string source = "<h:html xmlns:h='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'>\r\n<h:head/><h:body><h:p id='p' class='body-text' lang = 'de' xml:lang=\"de\"><h:span id='s'>word 😀 &amp; text</h:span><h:a href='#s'>back</h:a></h:p><!-- <fake lang='pl'/> --></h:body></h:html>";
        const string emoji = "😀";
        var offset = source.IndexOf( emoji, StringComparison.Ordinal );
        var target = SourceLanguage.Describe( source, offset + emoji.Length, offset, ct: TestContext.Current.CancellationToken );
        Assert.True( target is { Name: "h:span", Id: "s", Language: null, InheritedLanguage: "de", Document: false, Line: 2 } );
        var preview = SourceLanguage.Preview( source, target, new( LanguageMode.Tag, "SR-latn" ), new(), ct: TestContext.Current.CancellationToken );
        const string opening = "<h:span id='s' lang=\"sr-Latn\" xml:lang=\"sr-Latn\">";
        Assert.True( preview.After == source.Replace( "<h:span id='s'>", opening )
            && preview.Changes.Count == 1
            && preview.After.Substring( preview.MapOffset( offset ), emoji.Length ) == emoji );
        var changed = SourceLanguage.Describe( preview.After, preview.MapOffset( offset ), preview.MapOffset( offset ), ct: TestContext.Current.CancellationToken );
        Assert.True( changed is { Language: "sr-Latn", XmlLanguage: "sr-Latn", InheritedLanguage: "de" } );
        var inherited = SourceLanguage.Preview( preview.After, changed, new( LanguageMode.Inherit ), new(), ct: TestContext.Current.CancellationToken );
        var inheritedTarget = SourceLanguage.Describe( inherited.After, inherited.MapOffset( preview.MapOffset( offset ) ), inherited.MapOffset( preview.MapOffset( offset ) ), ct: TestContext.Current.CancellationToken );
        Assert.True( inheritedTarget.Language is null
            && inheritedTarget.XmlLanguage is null
            && inheritedTarget.InheritedLanguage == "de"
            && inherited.After.Contains( "id='s'" )
            && inherited.After.Contains( "<!-- <fake lang='pl'/> -->" ) );
        using var json = JsonDocument.Parse( JsonSerializer.Serialize( target, LanguageJson.Default.SourceLanguageTarget ) );
        Assert.True( !json.RootElement.TryGetProperty( "Source", out _ ) );
    }

    // Issue #176 (EDIT-14): document language changes only its scope; this protects child overrides, the active
    // profile and the stale-source guards for unknown and inherited languages.
    [ Fact( DisplayName = "Document unknown and inherit language scopes preserve child overrides and active profile and stale-source guards" ) ]
    public void PreservesLanguageScopes()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'><head/><body><p id='p' lang='de' xml:lang='de'>text</p><img id='image' src='image.png' alt='Image'/></body></html>";
        var root = SourceLanguage.Describe( source, 0, 0, true, ct: TestContext.Current.CancellationToken );
        var preview = SourceLanguage.Preview( source, root, new( LanguageMode.Tag, "sr-cYRL" ), new(), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( preview.After );
        XNamespace ns = "http://www.w3.org/1999/xhtml";
        Assert.True( root.Document
            && xml.Root!.Attribute( "lang" )!.Value == "sr-Cyrl"
            && xml.Root.Attribute( XNamespace.Xml + "lang" )!.Value == "sr-Cyrl"
            && xml.Descendants( ns + "p" ).Single().Attribute( "lang" )!.Value == "de" );
        var image = SourceLanguage.Describe( source, source.IndexOf( "<img", StringComparison.Ordinal ), source.IndexOf( "<img", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        var unknown = SourceLanguage.Preview( source, image, new( LanguageMode.Unknown ), new(), ct: TestContext.Current.CancellationToken );
        Assert.True( unknown.After.Contains( "alt='Image' lang=\"\" xml:lang=\"\"/>" )
            && XDocument.Parse( unknown.After ).Descendants( ns + "img" ).Single().Attribute( "lang" )!.Value == "" );
        var paragraph = SourceLanguage.Describe( source, source.IndexOf( "text", StringComparison.Ordinal ), source.IndexOf( "text", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        var baseline = new ValidationProfile();
        var profile = baseline with
        {
            AllowedAttributes = ValidationProfile.Set( baseline.AllowedAttributes.Where( name => name != "xml:lang" ) )
        };
        var rejected = false;
        try
        {
            SourceLanguage.Preview( source, paragraph, new( LanguageMode.Tag, "sr-Latn" ), profile, ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected );
        var inherited = SourceLanguage.Preview( source, paragraph, new( LanguageMode.Inherit ), profile, ct: TestContext.Current.CancellationToken );
        Assert.True( XDocument.Parse( inherited.After ).Descendants( ns + "p" ).Single().Attributes().All( attribute => attribute.Name.LocalName != "lang" ) );
        rejected = false;
        try
        {
            SourceLanguage.Preview( source + "<!-- newer -->", paragraph, new( LanguageMode.Tag, "en" ), new(), ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidOperationException )
        {
            rejected = true;
        }

        Assert.True( rejected );
        var unchanged = SourceLanguage.Preview( source, root, new( LanguageMode.Tag, "en" ), new(), ct: TestContext.Current.CancellationToken );
        Assert.True( unchanged.Changes.Count == 0 && unchanged.After == source );
        Canceled( () => SourceLanguage.Describe( source, 0, 0, ct: new CancellationToken( true ) ) );
    }
}
