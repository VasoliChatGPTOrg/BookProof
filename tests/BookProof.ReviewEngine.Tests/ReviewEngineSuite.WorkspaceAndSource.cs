using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vipl.BookProof.Core.Localization;
using Xunit;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{

    // Introduced by 51f56cb2 "Persist open document state and validate versioned project review data" (no issue cited):
    // a versioned manifest keeps the review, proof calibration, profile and independent editor locations together.
    [ Fact( DisplayName = "Versioned project manifests retain review proof calibration profile and independent editor locations together" ) ]
    public async Task ProjectVersion()
    {
        var before = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken );
        var after = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var pdf = await File.ReadAllBytesAsync( Path.Combine( SamplesDirectory, "source.pdf" ), cancellationToken: TestContext.Current.CancellationToken );
        var options = new CompareOptions( false, false, true, TextScope.All );
        var comparison = ComparisonEngine.Compare( before, after, options, ct: TestContext.Current.CancellationToken );
        var change = comparison.Changes.First();
        var marker = comparison.Before.Pages.First();
        var region = new PdfReferenceRegion( Convert.ToHexString( SHA256.HashData( pdf ) ), 2, .1, .2, .3, .4 );
        var proof = new PdfVerification( change.Fingerprint,
            region.SourceHash,
            2,
            change.BeforeStart,
            change.BeforeLength,
            change.AfterStart,
            change.AfterLength,
            "original.html",
            "book.xhtml",
            "versioned-calibration",
            region,
            DateTimeOffset.Parse( "2026-11-16T12:00:00Z", CultureInfo.InvariantCulture ),
            TextScope.All );
        var defaults = new ValidationProfile();
        var project = new ReviewProject
        {
            Before = before,
            After = after,
            PdfContent = [ .. pdf ],
            PdfName = "versioned-scan.pdf",
            PdfPage = 2,
            Options = options,
            Reviewed = [ change.Fingerprint ],
            PdfRegions = [ region ],
            PdfVerifications = [ proof ],
            PageMapping = new()
            {
                Offset = 3,
                Anchors = [ new( marker.Key, 2 ) ]
            },
            Profile = defaults with
            {
                AllowedClasses = ValidationProfile.Set( defaults.AllowedClasses.Append( "editorial-note" ) ),
                AllowedCssProperties = ValidationProfile.Set( defaults.AllowedCssProperties.Where( name => name != "letter-spacing" ) ),
                AllowInlineStyles = true
            }
        };
        var state = project.Workspace;
        state.Mode = WorkMode.Compare;
        state.ThreeWay = true;
        state.ActiveSide = BookSide.Revision;
        state.ActivePath = "book.xhtml";
        state.Editor = EditorView.Split;
        state.ViewFor( BookSide.Original, "original.html" ).Editor = EditorView.Code;
        var view = state.ViewFor( BookSide.Revision, "book.xhtml" );
        view.Editor = EditorView.Split;
        view.ActiveSubview = EditorView.Code;
        view.Selection = new( new( BookSide.Revision, "book.xhtml" )
        {
            SourceOffset = 20
        }, new( BookSide.Revision, "book.xhtml" )
        {
            SourceOffset = 8
        } );
        view.CodeReading = new( new( BookSide.Revision, "book.xhtml" )
        {
            SourceOffset = 8
        }, .25 );
        view.DesignReading = new( new( BookSide.Revision, "book.xhtml", "page1" ), .5 );
        state.ViewFor( BookSide.Revision, "nav.xhtml" ).Editor = EditorView.Code;
        state.OpenDocuments[ BookSide.Revision ] = [ "nav.xhtml", "book.xhtml", "nav.xhtml", "missing.xhtml" ];
        state.PdfView = new()
        {
            Page = 2,
            Zoom = 1.3,
            FitWidth = false,
            ViewportX = .2,
            ViewportY = .4
        };
        await WithTemporaryProjectAsync( async path =>
        {
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            await using ( var zip = await ZipFile.OpenReadAsync( path, cancellationToken: TestContext.Current.CancellationToken ) )
            {
                using ( var json = await JsonDocument.ParseAsync( await zip.GetEntry( "project.json" )!.OpenAsync( cancellationToken: TestContext.Current.CancellationToken ), cancellationToken: TestContext.Current.CancellationToken ) )
                {
                    Assert.True( json.RootElement.GetProperty( "Version" ).GetInt32() == ReviewProject.CurrentVersion
                        && json.RootElement.GetProperty( "Workspace" ).GetProperty( "Version" ).GetInt32() == WorkspaceState.CurrentVersion );
                }
            }

            // #656. Legacy projects must load without compatibility warnings.
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.False( loaded.RequiresCompatibilityCopy );
            Assert.Empty( loaded.LoadWarnings );
            Assert.True( loaded.Reviewed.SetEquals( project.Reviewed )
                && loaded.PdfVerifications.Single() == proof
                && loaded.PdfRegions.Single() == region
                && loaded.PageMapping.Offset == 3
                && loaded.PageMapping.Anchors.SequenceEqual( project.PageMapping.Anchors )
                && loaded.Profile.AllowedClasses.SetEquals( project.Profile.AllowedClasses )
                && loaded.Profile.AllowedCssProperties.SetEquals( project.Profile.AllowedCssProperties )
                && loaded.Profile.AllowInlineStyles
                && loaded.Options == options );
            var restored = loaded.Workspace.ViewFor( BookSide.Revision, "book.xhtml" );
            Assert.True( restored is { Editor: EditorView.Split, ActiveSubview: EditorView.Code }
                && restored.Selection!.Anchor.SourceOffset == 20
                && restored.Selection.Active.SourceOffset == 8
                && restored.CodeReading?.Fraction == .25
                && restored.DesignReading?.Fraction == .5
                && loaded.Workspace.Documents.ContainsKey( "Revision:nav.xhtml" )
                && loaded.Workspace.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "nav.xhtml", "book.xhtml" } )
                && loaded.Workspace.PdfView is { ViewportY: .4, Zoom: 1.3 } );
            Assert.True( loaded.PdfContent.SequenceEqual( pdf )
                && before.Resources.All( r => loaded.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) )
                && after.Resources.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) )
                && ComparisonEngine.Compare( loaded.Before!, loaded.After!, loaded.Options, ct: TestContext.Current.CancellationToken ).Changes.Select( item => item.Fingerprint ).SequenceEqual( comparison.Changes.Select( item => item.Fingerprint ) ) );
        } );
    }

    [ Fact( DisplayName = "Markup and chapter splits do not create lexical changes" ) ]
    public async Task MarkupBoundaries()
    {
        var a = await Html( "<p>Ovo je <i>isti</i> tekst.</p>" );
        var b = await Html( "<section class='chapter'><h1>Ovo je <em>isti</em> tekst.</h1></section>" );
        Assert.Empty( Compare( a, b ).Changes );
    }

    [ Fact( DisplayName = "Inline tag boundaries do not split words" ) ]
    public async Task InlineBoundaries()
    {
        Assert.Empty( Compare( await Html( "<p>filo<i>zofija</i></p>" ), await Html( "<p>filozofija</p>" ) ).Changes );
    }

    [ Fact( DisplayName = "NFC and decomposed Unicode compare equal" ) ]
    public async Task NormalizedUnicode()
    {
        Assert.Empty( Compare( await Html( "<p>c\u0301</p>" ), await Html( "<p>ć</p>" ) ).Changes );
    }

    [ Fact( DisplayName = "NBSP, wrapping and ordinary spaces compare equal" ) ]
    public async Task NonBreakingSpace()
    {
        Assert.Empty( Compare( await Html( "<p>Ovo&nbsp;je\n tekst.</p>" ), await Html( "<p>Ovo je tekst.</p>" ) ).Changes );
    }
}
