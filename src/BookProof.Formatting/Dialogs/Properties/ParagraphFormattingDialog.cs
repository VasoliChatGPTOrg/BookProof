using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.Formatting;

public sealed record ParagraphFormatField( string Property, string Label, string? Value, bool Mixed, bool Local = false );

public sealed record ParagraphFormatRequest( int Paragraphs, ImmutableArray<ParagraphFormatField> Fields )
{
    /// <summary>Only the explicit Inherited button returns empty values. The normal Apply button validates every value as CSS.</summary>
    public static ImmutableDictionary<string, string> InheritValues( IEnumerable<string> properties ) =>
        properties.ToImmutableDictionary( property => property, _ => string.Empty, StringComparer.Ordinal );
}

/// <summary>Only explicitly checked properties become local paragraph overrides.</summary>
public class CssPropertyDialog : DialogView
{
    private readonly Dictionary<string, ( CheckBox Enabled, TextBox Value )> _fields = [];
    private readonly TextBlock _error;
    private readonly Button _apply;
    private readonly Button? _inherit;
    private readonly ImmutableHashSet<string> _local;

    public ImmutableDictionary<string, string>? Candidate { get; private set; }

    /// <param name="title">The window title, repeated as the dialog's heading.</param>
    /// <param name="help">The explanation shown under the heading.</param>
    /// <param name="applyLabel">The label and accessible name of the primary button.</param>
    /// <param name="requestedFields">The properties offered, each with its current value or a mixed state.</param>
    /// <param name="leading">An optional control shown above the property rows, such as a name the result also needs.</param>
    protected CssPropertyDialog( string title, string help, string applyLabel, ImmutableArray<ParagraphFormatField> requestedFields, Control? leading = null )
    {
        Classes.Add( StudioClasses.ParagraphFormattingDialog );
        Title = title;
        CanResize = true;
        _error = Forms.Register( "ParagraphFormattingError", WrappedText( "" ) );
        var fields = new StackPanel
        {
            Classes = { StudioClasses.ParagraphPropertyFields }
        };
        if ( leading is not null )
        {
            fields.Children.Add( leading );
        }

        foreach ( var field in requestedFields )
        {
            var key = field.Property.Replace( '-', '_' );
            var enabled = Forms.Register( "ParagraphUse_" + key, new CheckBox
            {
                Content = field.Label
            }, ControlsText.Format( FormattingText.ApplyParagraphProperty, field.Label ) );
            var value = Forms.Register( "ParagraphValue_" + key, new TextBox
            {
                Text = field.Mixed ? "" : field.Value ?? "",
                PlaceholderText = field.Mixed ? FormattingText.MixedFormattingValues : ControlsText.Inherited
            }, field.Label );
            var row = new Grid
            {
                ColumnDefinitions = StudioLayout.Columns( "ParagraphFormattingDialog.Columns" ),
                Children = { enabled }
            };
            Grid.SetColumn( value, 1 );
            row.Children.Add( value );
            fields.Children.Add( row );
            _fields.Add( field.Property, ( enabled, value ) );
        }

        _local = requestedFields.Where( field => field.Local ).Select( field => field.Property ).ToImmutableHashSet( StringComparer.Ordinal );
        if ( !_local.IsEmpty )
        {
            _inherit = Forms.ActionButton( "ParagraphFormattingInherit", ControlsText.Inherited,
                () => Close( ParagraphFormatRequest.InheritValues( _local.Where( property => _fields[ property ].Enabled.IsChecked == true ) ) ) );
            fields.Children.Add( _inherit );
        }
        _error.Classes.Add( StudioClasses.FileError );
        fields.Children.Add( _error );
        _apply = Forms.Register( "ParagraphFormattingApply", Forms.PrimaryButton( applyLabel, Result ), applyLabel );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( help ) ], _apply, fields );
        foreach ( var ( enabled, value ) in _fields.Values )
        {
            enabled.PropertyChanged += ( _, args ) =>
            {
                if ( args.Property == ToggleButton.IsCheckedProperty )
                {
                    Refresh();
                }
            };
            value.WhenTextChanges( Refresh );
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
        if ( _inherit is not null )
        {
            _inherit.IsEnabled = _local.Overlaps( selected.Keys );
        }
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

public sealed class ParagraphFormattingDialog( ParagraphFormatRequest request ) : CssPropertyDialog(
    FormattingText.DirectParagraphFormatting, ControlsText.Format( FormattingText.DirectParagraphFormattingHelp, request.Paragraphs ),
    FormattingText.ApplyToSelectedParagraphs, request.Fields );
