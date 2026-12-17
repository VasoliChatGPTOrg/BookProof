using Vipl.BookProof.Validation.Localization;
using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.Validation.Tests;

public sealed class ValidationSuite
{
    // #643. Every rule must retain its localized caption when the inspector is installed independently.
    [ Fact( DisplayName = "Every inspection rule resolves its composed caption from the domain catalog" ) ]
    public void InspectionMessages()
    {
        var rules = typeof( InspectionRow ).Assembly.GetType( "Vipl.BookProof.Validation.InspectionRule", throwOnError: true )!;
        Assert.True( Enum.GetNames( rules ).All( rule => ValidationErrors.Resources.GetString( "InspectionRule" + rule, CultureInfo.InvariantCulture ) is { Length: > 0 } ) );
    }

    // #643. Integrity validation must work without project editing or UI assemblies.
    [ Fact ]
    public async Task RejectBrokenDocumentLinks()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await Book.LoadBytesAsync( "example.html", "<p>Start</p>"u8.ToArray(), ct: token );
        var profile = new ValidationProfile();
        var initial = EditConformance.Findings( book, profile, token );
        var broken = await Book.LoadBytesAsync( "example.html", "<p><a href=\"#missing\">Missing</a></p>"u8.ToArray(), ct: token );
        Assert.Throws<BookOperationRefusedException>( () => EditConformance.ThrowIfIntroduced( initial, broken, profile, token ) );
    }

    // #643. The source projection omits scripts, while the inspector must report them.
    [ Fact ]
    public async Task ScriptRemainsAnInspectionError()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await Book.LoadBytesAsync( "script.html", "<p>Text</p><script>alert('junk')</script>"u8.ToArray(), ct: token );
        Assert.Contains( Inspector.Inspect( book, new ValidationProfile(), cancellationToken: token ), row => row is { Severity: "Error", Name: "Unapproved element" } );
    }
}
