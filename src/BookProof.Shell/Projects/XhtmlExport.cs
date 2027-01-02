using System.Xml.Linq;

namespace Vipl.BookProof.Shell;

/// <summary>Write one standalone document without applying the draft to its book.</summary>
public static class XhtmlExport
{
    public static async Task WriteAsync( string source, string path, IEnumerable<string?> protectedPaths )
    {
        var xhtml = await Task.Run( () =>
        {
            // Preserve namespace bindings, inline whitespace and text. Resolve source entities before dropping the external DTD.
            using var reader = SourceText.ReadXml( source );
            var root = XDocument.Load( reader, LoadOptions.PreserveWhitespace ).Root!;
            var serialized = XmlSyntax.Utf8Declaration + root.ToString( SaveOptions.DisableFormatting );
            SourceBuffer.ValidateXhtml( serialized );
            return serialized;
        } );
        await OutputFile.WriteTextAsync( path, EpubFormat.XhtmlExtension, xhtml, protectedPaths,
            ShellText.XhtmlExtensionRequired, ShellText.ChooseAnotherDestination );
    }
}
