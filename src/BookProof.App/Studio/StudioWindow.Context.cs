using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateDocumentStatus( )
    {
        UpdateBookSourceHeaders( );
        UpdateDocumentTabStates( );
        UpdateSourceDiagnostics( );
        UpdateHistoryCommands( );
        QueueFind( );
        UpdateZoomStatus( );
        UpdateSyncControls( );
        UpdateSourceColumnCommands( );
        QueuePositionStatus( );
        string text;
        if ( _pdfFocused )
        {
            text = $"PDF · {Session.Project.PdfName ?? "No PDF"} · Read-only · PDF page {Session.Project.PdfPage} of {_livePdfCount} · {( State.PdfView.NightColors ? "Night colors (display only)":"Original scan colors" )}";
        }
        else if ( State.ActivePath is { } path )
        {
            var buffer = Session.Buffers.FirstOrDefault( b=>b.Side == State.ActiveSide && b.Path == path );
            var readOnly = State.ActiveSide == BookSide.Original || buffer?.ReadOnly == true;
            var status = buffer?.Error != null ? ( readOnly ? "Read-only · Invalid source":buffer.Modified ? "Invalid draft":"Invalid source" ):buffer?.Modified == true ? "Draft":readOnly ? "Read-only":"Editable";
            var scope = State.Scope == BookViewScope.CurrentHtml ? "Current HTML":"Entire EPUB";
            text = $"{State.ActiveSide} · {path} · {status} · {State.Editor} · {scope}";
            if ( buffer?.Error is { } error )
            {
                text += " · " + error;
            }
        }
        else
        {
            text = "No document selected";
        }

        DocumentStatus.Text = text;
        Describe( DocumentStatus, text );
        var draft = State.ActivePath is { } current ? Session.Buffers.FirstOrDefault( buffer=>buffer.Side == State.ActiveSide && buffer.Path == current ):null;
        var comparisonHelp = State.Mode != WorkMode.Compare || _liveComparison == null || _pdfFocused ? "":State.Editor == EditorView.Code ? "Raw source view. Semantic changes are named in Changes; use Design or Split for visual difference marks.":draft?.Modified == true ? "This edited pane shows its draft or last valid preview without committed difference marks. Comparison and Changes use committed sources.":"In Design, removed Original text is struck through and inserted Revision text is underlined. Color is an additional cue. Changes also names Added, Removed or Changed text.";
        AutomationProperties.SetHelpText( DocumentStatus, comparisonHelp );
        SourcePositionStatus.IsVisible = false;
        if ( ! _pdfFocused && ( State.Editor is EditorView.Code or EditorView.Split ) && State.ActivePath is { } active &&
            CodeEditors.TryGetValue( State.ActiveSide + ":" + active, out var editor ) && Session.BookFor( State.ActiveSide ) is { } book )
        {
            var buffer = Session.Buffers.FirstOrDefault( b=>b.Side == State.ActiveSide && b.Path == active );
            var document = book.AllDocuments.FirstOrDefault( d=>d.Path == active );
            var encoding = buffer?.Modified == true ? "UTF-8 on Apply":document?.Dirty == true ? "UTF-8":Book.SourceEncodingName( book.Resources[ active ] ).ToUpperInvariant( );
            var kind = document != null ? ( book.IsEpub ? "XHTML":"HTML" ):System.IO.Path.GetExtension( active ).TrimStart( '.' ).ToUpperInvariant( );
            if ( kind.Length == 0 )
            {
                kind = book.GetResourceCatalog( ).First( r=>r.Path == active ).Group == ResourceGroup.Styles ? "CSS":"Text";
            }

            var position = $"{kind} · {encoding} · Source {editor.TextArea.Caret.Line}:{editor.TextArea.Caret.Column}";
            var feature = SourceFeatures.GetValueOrDefault( editor );
            if ( feature?.Truncated == true )
            {
                position += " · folding/highlight region limit reached";
            }

            if ( feature?.AnalysisError != null )
            {
                position += " · folding/matching unavailable";
            }

            SourcePositionStatus.Text = position;
            SourcePositionStatus.IsVisible = true;
            ToolTip.SetTip( SourcePositionStatus, position + ( feature?.AnalysisError is { } detail ? "\n" + detail:feature?.Truncated == true ? $"\nUp to {SourceLayout.MaximumRegions} fold regions and tag/bracket pairs are indexed.":"" ) );
            AutomationProperties.SetName( SourcePositionStatus, position );
        }
    }
}
