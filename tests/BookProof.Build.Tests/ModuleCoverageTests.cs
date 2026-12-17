using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class ModuleCoverageTests
{
    // #667. Avalonia emits U+0001 in generated helper names. One such name aborted the entire Cobertura attachment.
    [ Fact ]
    public void CoverageExcludesInvalidXmlNamesAndKeepsApplicationFunctions()
    {
        var settings = XDocument.Load( Path.Combine( Repository.Root, "build", "test-host", "Modules.runsettings" ) );
        Assert.Equal( "true", Assert.Single( settings.Descendants( "TreatNoTestsAsError" ) ).Value );
        Assert.Equal( "cobertura", Assert.Single( settings.Descendants( "Format" ) ).Value );
        var pattern = Assert.Single( settings.Descendants( "Function" ) ).Value;
        Assert.Matches( pattern, "CompiledAvaloniaXaml.XamlIlHelpers.____\u0001\u0001\u0001\u0001.Populate" );
        Assert.DoesNotMatch( pattern, "Vipl.BookProof.UI.Themes.StudioMetrics.Apply" );
    }
}
