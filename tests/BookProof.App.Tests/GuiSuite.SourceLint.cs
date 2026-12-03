namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string LintedSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Lint</title><style>p { colr: red }</style></head><body><p id='a'>One</p><p id='a'>Two</p><a href='#gone'>x</a></body></html>";

    private void SourceLintChecks()
    {
        Test( "Code shows each finding of the exact draft as an underline, a gutter mark and a hover message, lists all in Problems, and drops corrected and stale ones",
            () =>
        {
            var ( studio, code, _ ) = OpenSourceAt( LintedSource, "<body>", 0 );
            var markers = studio.SourceMarkers[ code ];
            Pump( markers.UpdateNow() );
            string Ranges() => string.Join( " | ", markers.Current.Select( finding => code.Text.Substring( finding.Offset, finding.Length ) ) );
            Check( Ranges() == "colr | a | #gone", "The draft's findings were not the unknown property, the duplicate ID and the missing target: " + Ranges() );
            code.TextArea.TextView.InvalidateLayer( markers.Layer );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            using ( studio.CaptureRenderedFrame() )
            {
            }

            SaveCapture( studio, "source-lint-markers.png" );
            var rows = Find<ListBox>( studio, "StudioSourceDiagnostics" ).Items.OfType<SourceDiagnosticRow>().ToArray();
            Check( markers.UnderlinesDrawn >= 3 && rows.Length == 3 && SourceDiagnosticMarkers.Describe( markers.Current[ 1 ] ).Contains( "“a”", StringComparison.Ordinal ),
                $"The findings were not drawn and listed: {markers.UnderlinesDrawn} underlines, {rows.Length} rows" );

            Pump( studio.NavigateSourceDiagnosticAsync( rows[ 2 ] ) );
            Dispatcher.UIThread.RunJobs();
            code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            markers = studio.SourceMarkers[ code ];
            Check( code.SelectedText == "#gone", "Problems did not select the exact range: " + code.SelectedText );
            code.Document.Replace( code.Text.IndexOf( "<p id='a'>Two", StringComparison.Ordinal ) + 7, 1, "b" );
            Pump( studio.NavigateSourceDiagnosticAsync( rows[ 1 ] ) );
            Check( studio.GlobalStatus.Text == UiText.SourceDiagnosticIsStaleSelectTheCurrentError && markers.Current.IsEmpty, "A stale finding was still shown or navigated to" );
            Pump( markers.UpdateNow() );
            Check( Ranges() == "colr | #gone" && !studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "id='b'", StringComparison.Ordinal ),
                "Correcting one finding did not leave the others, or the draft was applied: " + Ranges() );
            studio.CloseTestSession();
        } );
    }
}
