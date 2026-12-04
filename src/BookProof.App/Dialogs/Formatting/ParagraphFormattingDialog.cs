namespace Vipl.BookProof.App.Dialogs.Formatting;

internal sealed record ParagraphFormatField( string Property, string Label, string? Value, bool Mixed );

internal sealed record ParagraphFormatRequest( int Paragraphs, ImmutableArray<ParagraphFormatField> Fields );

/// <summary>Only explicitly checked properties become local paragraph overrides.</summary>
internal class CssPropertyDialog : StudioDialog
{
    private readonly Dictionary<string, ( CheckBox Enabled, TextBox Value )> _fields = [];
    private readonly TextBlock _error;
    private readonly Button _apply;

    internal ImmutableDictionary<string, string>? Candidate { get; private set; }

    /// <param name="title">The window title, repeated as the dialog's heading.</param>
    /// <param name="help">The explanation shown under the heading.</param>
    /// <param name="applyLabel">The label and accessible name of the primary button.</param>
    /// <param name="requestedFields">The properties offered, each with its current value or a mixed state.</param>
    /// <param name="leading">An optional control shown above the property rows, such as a name the result also needs.</param>
    protected CssPropertyDialog( string title, string help, string applyLabel, ImmutableArray<ParagraphFormatField> requestedFields, Control? leading = null )
    {
        Classes.Add( "studio-paragraph-formatting-dialog" );
        Title = title;
        CanResize = true;
        _error = Register( "ParagraphFormattingError", StudioControls.WrappedText( "" ) );
        var fields = new StackPanel
        {
            Classes = { "studio-paragraph-property-fields" }
        };
        if ( leading is not null )
        {
            fields.Children.Add( leading );
        }

        foreach ( var field in requestedFields )
        {
            var key = field.Property.Replace( '-', '_' );
            var enabled = Register( "ParagraphUse_" + key, new CheckBox
            {
                Content = field.Label
            }, UiText.Format( UiText.ApplyParagraphProperty, field.Label ) );
            var value = Register( "ParagraphValue_" + key, new TextBox
            {
                Text = field.Mixed ? "" : field.Value ?? "",
                PlaceholderText = field.Mixed ? UiText.MixedFormattingValues : UiText.Inherited
            }, field.Label );
            var row = new Grid
            {
                Classes = { "studio-paragraph-property-row" },
                ColumnDefinitions = StudioLayout.Columns( "ParagraphFormattingDialog.Columns" ),
                Children = { enabled }
            };
            Grid.SetColumn( value, 1 );
            row.Children.Add( value );
            fields.Children.Add( row );
            _fields.Add( field.Property, ( enabled, value ) );
        }

        _error.Classes.Add( "studio-error" );
        fields.Children.Add( _error );
        _apply = Register( "ParagraphFormattingApply", PrimaryButton( applyLabel, Result ), applyLabel );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( help ) ], _apply, fields );
        foreach ( var ( enabled, value ) in _fields.Values )
        {
            enabled.PropertyChanged += ( _, args ) =>
            {
                if ( args.Property == CheckBox.IsCheckedProperty )
                {
                    Refresh();
                }
            };
            value.PropertyChanged += ( _, args ) =>
            {
                if ( args.Property == TextBox.TextProperty )
                {
                    Refresh();
                }
            };
        }

        Refresh();
    }

    /// <summary>The value the dialog closes with when the user confirms: the checked properties unless a subclass adds more.</summary>
    protected virtual object? Result() => Candidate;

    private void Refresh()
    {
        foreach ( var ( enabled, value ) in _fields.Values )
        {
            value.IsEnabled = enabled.IsChecked == true;
        }

        Candidate = null;
        _error.Text = "";
        var selected = _fields.Where( pair => pair.Value.Enabled.IsChecked == true )
            .ToDictionary( pair => pair.Key, pair => pair.Value.Value.Text ?? "", StringComparer.Ordinal );
        if ( selected.Count > 0 )
        {
            try
            {
                Candidate = DirectFormatting.ValidateProperties( selected ).ToImmutableDictionary( StringComparer.Ordinal );
            }
            catch ( InvalidDataException error )
            {
                _error.Text = error.Message;
            }
        }

        _apply.IsEnabled = Candidate is not null;
    }
}

internal sealed class ParagraphFormattingDialog( ParagraphFormatRequest request ) : CssPropertyDialog(
    UiText.DirectParagraphFormatting, UiText.Format( UiText.DirectParagraphFormattingHelp, request.Paragraphs ),
    UiText.ApplyToSelectedParagraphs, request.Fields )
{
}
