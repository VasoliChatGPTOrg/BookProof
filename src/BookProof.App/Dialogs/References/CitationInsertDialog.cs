namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>The records a new citation cites, with their locators and affixes, and whether it replaces the selected text.</summary>
internal sealed record CitationInsertChoice( ImmutableArray<CitationItem> Items, CitationPlacement Placement );

/// <summary>
/// Composes a new citation from project records at the caret: the cited records in order with their locators, prefixes, suffixes and
/// suppress-author flags, and a live preview rendered by the project's citation style at this position of the book. Selected text
/// stays unless the reader explicitly chooses to replace it; previewing and cancelling change nothing.
/// </summary>
internal sealed class CitationInsertDialog : CitationDialog
{
    internal CitationInsertDialog( CitationInsertionContext context )
    {
        Title = UiText.RibbonAddCitation;
        Classes.Add( "studio-presentation-dialog" );
        List<CitationItem> items = [];
        DialogOption<CitationPlacement>[] placements = context.ReplaceRefusal is null
            ? [ new( CitationPlacement.AtCaret, UiText.CitationKeepSelection ), new( CitationPlacement.ReplaceSelection, UiText.CitationReplaceSelection ) ]
            : [ new( CitationPlacement.AtCaret, UiText.CitationKeepSelection ) ];
        var placement = ChoiceField( "CitationInsertPlacement", placements, CitationPlacement.AtCaret, UiText.CitationPlacement );
        var preview = Register( "CitationInsertPreview", StudioControls.WrappedText( "" ), UiText.CitationPreview );
        var insert = Register( "CitationInsertApply", PrimaryButton( UiText.InsertCitation,
            () => new CitationInsertChoice( [ .. items ], ( ( DialogOption<CitationPlacement> ) placement.SelectedItem! ).Value ) ) );
        var editor = ClusterEditor( "CitationInsert", items, context.Records, Update );
        List<Control> fields = [ .. editor ];
        if ( context.LeftOut > 0 )
        {
            fields.Add( Register( "CitationInsertLeftOut", StudioControls.WrappedText( UiText.Format( UiText.CitationsLeftOut, context.LeftOut ) ) ) );
        }
        if ( context.SelectedText.Length > 0 )
        {
            fields.InsertRange( 0, [ StudioControls.WrappedText( UiText.Format( UiText.CitationSelectedText, context.SelectedText ) ), placement ] );
            if ( context.ReplaceRefusal is { } refusal )
            {
                fields.Insert( 2, StudioControls.WrappedText( refusal ) );
            }
        }

        // The preview stays above the scrolling fields, so every edit shows its rendering without scrolling.
        Content = ScrollingForm( [ DialogTitle( Title ),
            StudioControls.WrappedText( UiText.Format( UiText.CitationInsertionPoint, context.Path, context.Language ) ),
            new TextBlock
                {
                    Text = UiText.CitationPreview,
                    Classes = { "studio-property-section" }
                },
            preview ],
            insert,
            FormFields( [ .. fields ] ) );
        return;

        void Update()
        {
            if ( items.Count == 0 )
            {
                preview.Text = UiText.CitationPreviewEmpty;
                insert.IsEnabled = false;
                return;
            }

            try
            {
                var rendered = context.Preview( [ .. items ] );
                preview.Text = rendered.Findings.IsEmpty ? rendered.Text
                    : UiText.Format( UiText.TwoPartDetail, rendered.Text, string.Join( " ", rendered.Findings.Select( finding => finding.Message ) ) );
                insert.IsEnabled = CompleteCluster( items );
            }
            catch ( InvalidDataException error )
            {
                preview.Text = error.Message;
                insert.IsEnabled = false;
            }
        }
    }
}
