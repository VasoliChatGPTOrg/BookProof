using System.Globalization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ReportsAndPdf()
    {
        await Test( "EPUB 2 rules check the spine NCX mapping and flag incompatible XHTML", CheckEpub2Ruleset ).ConfigureAwait( false );
        await Test( "EPUB 3 rules report package version and missing navigation with an OPF location", CheckEpub3Ruleset ).ConfigureAwait( false );
        await Test( "Validation reports freeze semantic findings profile scope versions and unvalidated draft metadata",
            async () =>
            {
                var book = await Html( "<p id='p'>Text</p>" ).ConfigureAwait( false );
                var profile = new ValidationProfile();
                var rows = new List<InspectionRow>
                {
                    new( "Issues", "Broken internal link", "missing", "book.xhtml#ref", "Error", "Real <s>content</s>" ),
                    new( "Changes", "Page marker removed", "12", "original.html#p12", "Error" ),
                    new( "Issues", "Unapproved class", "custom", "book.xhtml · p", "Warning" ),
                    new( "Structure", "p", "view-only detail", "book.xhtml", "Info", "decorated UI must not be serialized" )
                };
                var snapshot = ValidationReportSnapshot.Capture( book, book, profile, 42, rows, validatedAt: DateTimeOffset.Parse( "2026-11-16T00:00:00+01:00", CultureInfo.InvariantCulture ) );
                rows.Clear();
                var buffer = new SourceBuffer( BookSide.Revision, "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body/></html>", false );
                buffer.Update( "<html>UNSAVED_SECRET" );
                var exported = snapshot.Export( "0.3.0.104", 43, true, true, [ buffer ], DateTimeOffset.Parse( "2026-11-16T01:00:00+01:00", CultureInfo.InvariantCulture ) );
                buffer.Update( "<html>NEWER_SECRET" );
                using var json = System.Text.Json.JsonDocument.Parse( ValidationReportExport.ToJson( exported ) );
                var root = json.RootElement;
                Check( root.GetProperty( "schemaVersion" ).GetInt32() == 1 && root.GetProperty( "applicationVersion" ).GetString() == "0.3.0.104" && root.GetProperty( "capturedProjectVersion" ).GetInt64() == 42 );
                Check( root.GetProperty( "scope" ).GetString() == "Committed revision + original semantic audit" && root.GetProperty( "validationCompleted" ).GetBoolean() && !root.GetProperty( "epubCheckRun" ).GetBoolean() && root.GetProperty( "errors" ).GetInt32() == 2 && root.GetProperty( "warnings" ).GetInt32() == 1 );
                Check( root.GetProperty( "profile" ).GetProperty( "AllowedClasses" ).GetArrayLength() > 0 && root.GetProperty( "findings" ).GetArrayLength() == 3 && root.GetProperty( "findings" )[ 0 ].GetProperty( "location" ).GetString() == "book.xhtml#ref" && root.GetProperty( "findings" )[ 0 ].GetProperty( "detail" ).GetString() == "Real <s>content</s>" );
                var state = root.GetProperty( "atExport" );
                Check( state.GetProperty( "committedResultsStale" ).GetBoolean() && state.GetProperty( "hasUnvalidatedDrafts" ).GetBoolean() && state.GetProperty( "unvalidatedDrafts" )[ 0 ].GetProperty( "revision" ).GetInt32() == 1 && state.GetProperty( "unvalidatedDrafts" )[ 0 ].GetProperty( "hasSyntaxError" ).GetBoolean() );
                var text = ValidationReportExport.ToJson( exported );
                Check( !text.Contains( "UNSAVED_SECRET" ) && !text.Contains( "NEWER_SECRET" ) && !text.Contains( "decorated UI" ) && exported.ValidatedAtUtc.Offset == TimeSpan.Zero && exported.GeneratedAtUtc.Offset == TimeSpan.Zero );
                var failed = ValidationReportSnapshot.Capture( book, null, profile, 44, [], "Profile failed" ).Export( "test", 44, false, false, [] );
                Check( failed is { ValidationCompleted: false, Failure: "Profile failed", Scope: "Committed revision", Findings.Count: 0 } );
                var html = ValidationReportExport.ToHtml( exported );
                Check( html.Contains( "Real &lt;s&gt;content&lt;/s&gt;", StringComparison.Ordinal ) && !html.Contains( "<s>", StringComparison.Ordinal ) );
                Check( html.Contains( System.Net.WebUtility.HtmlEncode( Vipl.BookProof.Core.Localization.ErrorText.ValidationReportStale ), StringComparison.Ordinal ) && html.Contains( "book.xhtml#ref", StringComparison.Ordinal ) );
                Check( ValidationReportExport.ToHtml( failed ).Contains( "<tbody></tbody>", StringComparison.Ordinal ) );
                var findings = exported.Findings.Select( finding => finding with
                {
                    Location = "čitanje.xhtml#ref"
                } ).ToArray();
                var plain = ValidationReportExport.ToText( exported with
                {
                    Findings = findings
                } );
                Check( plain.Contains( "čitanje.xhtml#ref", StringComparison.Ordinal ) && plain.Contains( "Real <s>content</s>", StringComparison.Ordinal ) );
                var empty = failed with
                {
                    ValidationCompleted = true,
                    Failure = null
                };
                Check( ValidationReportExport.ToText( empty ).Contains( Vipl.BookProof.Core.Localization.ErrorText.ValidationReportNoFindings, StringComparison.Ordinal ) );
                Check( !ValidationReportExport.ToText( failed ).Contains( Vipl.BookProof.Core.Localization.ErrorText.ValidationReportNoFindings, StringComparison.Ordinal ) );
            } ).ConfigureAwait( false );
        // Issue #499 (TD-52): validation reports are written through a generated JSON contract instead of reflection. The text
        // and the bytes of a saved report must stay exactly what the reflection serializer wrote, including the embedded
        // profile, the computed export state and an audit without an original, so earlier readers keep working.
        await Test( "Generated validation report JSON matches the reflection serializer in text and saved bytes",
            async () =>
            {
                var reflection = new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                };
                var book = await Html( "<p id='p'>Text</p>" ).ConfigureAwait( false );
                var rows = new List<InspectionRow>
                {
                    new( "Issues", "Broken internal link", "missing", "čitanje.xhtml#ref", "Error", "Real <s>content</s> & \"quotes\"" ),
                    new( "Changes", "Page marker removed", "12", "original.html#p12", "Warning" )
                };
                var buffer = new SourceBuffer( BookSide.Revision, "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body/></html>", false );
                buffer.Update( "<html>" );
                var validatedAt = DateTimeOffset.Parse( "2026-11-16T00:00:00+01:00", CultureInfo.InvariantCulture );
                ValidationReportDocument[] reports =
                [
                    ValidationReportSnapshot.Capture( book, book, new ValidationProfile(), 42, rows, validatedAt: validatedAt ).Export( "0.3.0.104", 43, true, false, [ buffer ], validatedAt ),
                    ValidationReportSnapshot.Capture( book, null, new ValidationProfile(), 44, [], "Profile failed", validatedAt ).Export( "test", 44, false, false, [], validatedAt )
                ];
                var directory = Directory.CreateTempSubdirectory( "bookproof-report-json" ).FullName;
                try
                {
                    foreach ( var report in reports )
                    {
                        Check( ValidationReportExport.ToJson( report ) == System.Text.Json.JsonSerializer.Serialize( report, reflection ), "The generated report JSON differs from the reflection output" );
                        var path = Path.Combine( directory, "report.json" );
                        await ValidationReportExport.WriteAsync( report, path, [] ).ConfigureAwait( false );
                        Check( ( await File.ReadAllBytesAsync( path ).ConfigureAwait( false ) ).AsSpan().SequenceEqual( System.Text.Json.JsonSerializer.SerializeToUtf8Bytes( report, reflection ) ),
                            "The saved report bytes differ from the reflection output" );
                    }
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } ).ConfigureAwait( false );
        // Issue #161 (VALID-09): a JSON report is written atomically, so cancellation keeps the previous report, and it never
        // replaces a known input, even through an alias, or accepts a non-JSON destination, so a failed export cannot destroy
        // data (27816614). Issue #512 (TD-65): the pre-cancelled token source covers only the calls that must observe it.
        await Test( "Validation JSON writes atomically protects known inputs and retains prior output on cancellation",
            async () =>
            {
                var directory = Directory.CreateTempSubdirectory( "bookproof-report-" ).FullName;
                try
                {
                    var book = await Html( "<p>Source</p>" ).ConfigureAwait( false );
                    var report = ValidationReportSnapshot.Capture( book, null, new(), 7, [] ).Export( "0.3.0.105", 7, false, false, [] );
                    var path = Path.Combine( directory, "report.json" );
                    var input = Path.Combine( directory, "input.json" );
                    await File.WriteAllTextAsync( input, "Original input" ).ConfigureAwait( false );
                    await File.WriteAllTextAsync( path, "Previous report" ).ConfigureAwait( false );
                    using ( var cancellation = new CancellationTokenSource() )
                    {
                        await cancellation.CancelAsync().ConfigureAwait( false );
                        try
                        {
                            await ValidationReportExport.WriteAsync( report, path, [ input ], cancellation.Token ).ConfigureAwait( false );
                            throw new CheckFailedException( "Cancellation ignored" );
                        }
                        catch ( OperationCanceledException )
                        {
                        }
                    }

                    Check( await File.ReadAllTextAsync( path ).ConfigureAwait( false ) == "Previous report" && !Directory.EnumerateFiles( directory, "*.tmp" ).Any() );
                    try
                    {
                        await ValidationReportExport.WriteAsync( report, input, [ input ] ).ConfigureAwait( false );
                        throw new CheckFailedException( "Known input overwritten" );
                    }
                    catch ( InvalidOperationException )
                    {
                    }
                    Check( await File.ReadAllTextAsync( input ).ConfigureAwait( false ) == "Original input" );
                    try
                    {
                        ValidationReportExport.ValidateDestination( Path.Combine( directory, "report.epub" ), [] );
                        throw new CheckFailedException( "Non-JSON output accepted" );
                    }
                    catch ( InvalidDataException )
                    {
                    }
                    if ( !OperatingSystem.IsWindows() )
                    {
                        var alias = Path.Combine( directory, "alias.json" );
                        File.CreateSymbolicLink( alias, input );
                        try
                        {
                            await ValidationReportExport.WriteAsync( report, alias, [ input ] ).ConfigureAwait( false );
                            throw new CheckFailedException( "Input alias overwritten" );
                        }
                        catch ( InvalidOperationException )
                        {
                        }
                        Check( await File.ReadAllTextAsync( input ).ConfigureAwait( false ) == "Original input" );
                    }
                    await ValidationReportExport.WriteAsync( report, path, [ input ] ).ConfigureAwait( false );
                    using var json = System.Text.Json.JsonDocument.Parse( await File.ReadAllTextAsync( path ).ConfigureAwait( false ) );
                    Check( json.RootElement.GetProperty( "capturedProjectVersion" ).GetInt64() == 7 && !Directory.EnumerateFiles( directory, "*.tmp" ).Any() );
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } ).ConfigureAwait( false );
        await Test( "PDF night colors persist as view preferences without changing book or PDF data and default off for older projects",
            async () =>
            {
                var book = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ) ).ConfigureAwait( false );
                var bytes = new byte[] { 1, 2, 3 };
                var project = new ReviewProject
                {
                    After = book,
                    PdfContent = [ .. bytes ]
                };
                project.Workspace.PdfView.NightColors = true;
                var original = book.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                var path = Path.Combine( Path.GetTempPath(), "pdf-night-" + Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    Check( loaded.Workspace.PdfView.NightColors && loaded.PdfContent.SequenceEqual( bytes ) && original.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
                }
                finally
                {
                    File.Delete( path );
                }
                Check( !WorkspaceState.Restore( project.Workspace, null, book, false ).PdfView.NightColors );
                var legacy = System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>( "{\"Version\":1,\"PdfView\":{\"Zoom\":1}}" );
                Check( !WorkspaceState.Restore( legacy, null, book, true ).PdfView.NightColors );
            } ).ConfigureAwait( false );
    }

    private async Task CheckEpub3Ruleset()
    {
        var session = await SourceSession().ConfigureAwait( false );
        var book = session.Project.After!;
        var packagePath = book.PackagePath!;
        var profile = ValidationProfile.FromJson( new ValidationProfile
        {
            Ruleset = EpubRuleset.Epub3
        }.ToJson() );
        Check( profile.Ruleset == EpubRuleset.Epub3 );
        Check( !Inspector.Inspect( book, profile ).Any( issue => issue.Name is "EPUB package version" or "EPUB navigation" ) );
        var package = XDocument.Parse( Book.Decode( book.Resources[ packagePath ] ) );
        package.Root!.SetAttributeValue( "version", "2.0" );
        foreach ( var item in package.Descendants().Where( element => element.Name.LocalName == "item" ) )
        {
            item.Attribute( "properties" )?.Remove();
        }
        book.Resources[ packagePath ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        var issues = Inspector.Inspect( book, profile ).Where( issue => issue.Source?.Path == packagePath ).ToArray();
        Check( issues.Any( issue => issue.Value.Contains( "3.0", StringComparison.Ordinal ) && issue.Value.Contains( "2.0", StringComparison.Ordinal ) ) );
        Check( issues.Any( issue => issue.Value.Contains( "nav property", StringComparison.Ordinal ) ) );
    }

    private async Task CheckEpub2Ruleset()
    {
        var session = await SourceSession().ConfigureAwait( false );
        var book = session.Project.After!;
        var profile = new ValidationProfile
        {
            Ruleset = EpubRuleset.Epub2
        };
        var wrong = Inspector.Inspect( book, profile );
        Check( wrong.Any( issue => issue.Source?.Path == book.PackagePath && issue.Name == "EPUB package version" ) );
        Check( wrong.Any( issue => issue.Source?.Path == book.PackagePath && issue.Name == "EPUB navigation" ) );
        Check( wrong.Any( issue => issue.Source?.Path == "nav.xhtml" && issue.Name == "EPUB content compatibility" ) );
        var path = book.PackagePath!;
        var package = XDocument.Parse( Book.Decode( book.Resources[ path ] ) );
        XNamespace opf = package.Root!.Name.Namespace;
        package.Root.SetAttributeValue( "version", "2.0" );
        package.Root.Element( opf + "spine" )!.SetAttributeValue( "toc", "ncx" );
        package.Root.Element( opf + "manifest" )!.Add( new XElement( opf + "item",
            new XAttribute( "id", "ncx" ), new XAttribute( "href", "toc.ncx" ), new XAttribute( "media-type", "application/x-dtbncx+xml" ) ) );
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        const string ncx = "toc.ncx";
        book.Resources[ ncx ] = [ .. Encoding.UTF8.GetBytes( "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/'><navMap><navPoint id='a'><content src='book.xhtml'/></navPoint></navMap></ncx>" ) ];
        Check( !Inspector.Inspect( book, profile ).Any( issue => issue.Name is "EPUB package version" or "EPUB navigation" ) );
    }
}
