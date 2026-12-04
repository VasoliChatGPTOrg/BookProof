namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string ExecutedMarker = "data-bookproof-executed";

    private void InertPreviewChecks()
    {
        // Issue #49 (VALID-05): a preview never executes scripts, handlers or executable URLs or loads external
        // resources; this covers the vectors that remained after the earlier checks, in every preview and in
        // validation.
        Test( "Design, Split and Entire EPUB previews keep frames, media, srcset, SVG, refresh, base, handler and executable-URL content inert and local, and validation reports it",
            () =>
        {
            using var probe = new LocalResourceProbe();
            var address = probe.Address;
            var revision = NavigationBook();
            const string mark = $"document.body.setAttribute('{ExecutedMarker}','yes')";
            var source = revision.GetDocumentSource( "second.xhtml" )
                .Replace( "</head>", $"<meta http-equiv='refresh' content='0;url={address}refresh.html'/><base href='{address}base/'/></head>", StringComparison.Ordinal )
                .Replace( "</body>",
                    $"""
                    <p><a id='script-link' href="javascript:{mark}">Script link</a> <a id='remote-link' href='{address}page.html'>Remote link</a></p>
                    <p id='handlers' onclick="{mark}" onmouseover="{mark}" onfocus="{mark}">Handlers</p>
                    <iframe src='{address}frame.html'></iframe><object data='{address}object.svg'></object><embed src='{address}embed.svg'/>
                    <video src='{address}video.mp4' poster='{address}poster.png'></video><audio src='{address}audio.mp3'></audio>
                    <p><img src='{address}picture.png' srcset='{address}srcset.png 2x' alt='Remote picture'/></p>
                    <svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='10' height='10'><image href='{address}svg.png' xlink:href='{address}xlink.png' width='10' height='10'/><script>{mark}</script></svg>
                    </body>
                    """,
                    StringComparison.Ordinal );
            Pump( revision.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
            var baseline = Snapshot( revision );
            var studio = OpenRevision( revision );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            foreach ( var view in new[] { "view-design", "view-split" } )
            {
                Execute( studio, view );
                studio.UpdateLayout();
                using var frame = studio.CaptureRenderedFrame();
                Check( frame is not null, view + " did not render" );
            }

            studio.State.Scope = BookViewScope.EntireEpub;
            Pump( studio.RefreshLiveAsync() );
            studio.UpdateLayout();
            using ( studio.CaptureRenderedFrame() )
            {
            }

            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            // The document's base URI makes every reference non-local, so Code refuses to resolve them relative to the book.
            foreach ( var link in new[] { "javascript:" + mark, address + "page.html" } )
            {
                editor.CaretOffset = editor.Text.IndexOf( link, StringComparison.Ordinal ) + 1;
                Execute( studio, "source-open-reference" );
                Pump( studio.SourceNavigationTask );
                Check( studio.State.ActivePath == "second.xhtml" && studio.GlobalStatus.Text?.Contains( Vipl.BookProof.Core.Localization.ErrorText.ThisSourceDeclaresABaseURIUseBookTo, StringComparison.Ordinal ) == true,
                    $"Opening {link} under a base URI was not refused: {studio.GlobalStatus.Text}" );
                var refusal = "";
                try
                {
                    SourceNavigation.Resolve( revision, "second.xhtml", link );
                }
                catch ( InvalidDataException error )
                {
                    refusal = error.Message;
                }

                Check( refusal == Vipl.BookProof.Core.Localization.ErrorText.OnlyReferencesToResourcesInThisLoadedBookCan, $"{link} was not refused as a non-local reference: {refusal}" );
            }

            ChangeProfile( studio, profile => profile with
            {
                BlockExportOnErrors = false
            } );
            Execute( studio, "validation" );
            var findings = Find<ListBox>( studio, "StudioProblems" ).Items.OfType<InspectionRow>().Select( row => row.Name ).ToHashSet();
            Check( new[] { "Event handler", "Executable URL", "External resource" }.All( findings.Contains ),
                "Validation did not report: " + string.Join( ", ", new[] { "Event handler", "Executable URL", "External resource" }.Except( findings ) ) );
            Settle( studio );
            Check( probe.Connections == 0, "The preview or validation attempted resource connections: " + probe.Connections );
            Check( Preserved( revision, baseline ) && studio.Session.Project.After!.Documents.All( document => document.Dom.Body?.GetAttribute( ExecutedMarker ) is null ),
                "Preview executed book script or changed the book" );
            studio.CloseTestSession();
        } );
    }
}
