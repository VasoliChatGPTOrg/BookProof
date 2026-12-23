using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>The records a new citation cites, with their locators and affixes, and whether it replaces the selected text.</summary>
public sealed record CitationInsertChoice( ImmutableArray<CitationItem> Items, CitationPlacement Placement );

/// <summary>
/// Composes a new citation from project records at the caret: the cited records in order with their locators, prefixes, suffixes and
/// suppress-author flags, and a live preview rendered by the project's citation style at this position of the book. Selected text
/// stays unless the reader explicitly chooses to replace it; previewing and cancelling change nothing.
/// </summary>
public sealed class CitationInsertDialog : CitationDialog
{
    /// <summary>The Sources pane names the record that the citation cites from the start by its ID <paramref name="source"/> (#467).</summary>
    public CitationInsertDialog( string title, CitationInsertionContext context, string? source = null )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        List<CitationItem> items =
        [
            .. context.Records
                .Where( record => source is not null && CslItemData.IdOf( record.Key ) == source )
                .Select( record => new CitationItem( record.Key ) )
        ];
        DialogOption<CitationPlacement>[] placements = context.ReplaceRefusal is null
            ? [ new( CitationPlacement.AtCaret, ReferenceUiText.CitationKeepSelection ), new( CitationPlacement.ReplaceSelection, ReferenceUiText.CitationReplaceSelection ) ]
            : [ new( CitationPlacement.AtCaret, ReferenceUiText.CitationKeepSelection ) ];
        var placement = Forms.ChoiceField( "CitationInsertPlacement", placements, CitationPlacement.AtCaret, ReferenceUiText.CitationPlacement );
        var preview = Forms.Register( "CitationInsertPreview", WrappedText( "" ), ReferenceUiText.CitationPreview );
        var insert = Forms.Register( "CitationInsertApply", Forms.PrimaryButton( ReferenceUiText.InsertCitation,
            () => new CitationInsertChoice( [ .. items ], ( ( DialogOption<CitationPlacement> ) placement.SelectedItem! ).Value ) ) );
        var editor = ClusterEditor( "CitationInsert", items, context.Records, Update );
        List<Control> fields = [ .. editor ];
        if ( context.LeftOut > 0 )
        {
            fields.Add( Forms.Register( "CitationInsertLeftOut", WrappedText( ReferenceUiText.Format( ReferenceUiText.CitationsLeftOut, context.LeftOut ) ) ) );
        }
        if ( context.SelectedText.Length > 0 )
        {
            fields.InsertRange( 0, [ WrappedText( ReferenceUiText.Format( ReferenceUiText.CitationSelectedText, context.SelectedText ) ), placement ] );
            if ( context.ReplaceRefusal is { } refusal )
            {
                fields.Insert( 2, WrappedText( refusal ) );
            }
        }

        // The preview stays above the scrolling fields, so every edit shows its rendering without scrolling.
        Content = Forms.ScrollingForm( [ DialogTitle( Title ),
            WrappedText( ReferenceUiText.Format( ReferenceUiText.CitationInsertionPoint, context.Path, context.Language ) ),
            new TextBlock
                {
                    Text = ReferenceUiText.CitationPreview,
                    Classes = { StudioClasses.PropertySection }
                },
            preview ],
            insert,
            FormFields( [ .. fields ] ) );
        return;

        void Update()
        {
            if ( items.Count == 0 )
            {
                preview.Text = ReferenceUiText.CitationPreviewEmpty;
                insert.IsEnabled = false;
                return;
            }

            try
            {
                var rendered = context.Preview( [ .. items ] );
                preview.Text = rendered.Findings.IsEmpty ? rendered.Text
                    : ReferenceUiText.Format( ControlsText.TwoPartDetail, rendered.Text, string.Join( " ", rendered.Findings.Select( finding => finding.Message ) ) );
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
