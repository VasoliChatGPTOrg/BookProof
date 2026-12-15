namespace Vipl.BookProof.Findings;

/// <summary>
/// Edits the active validation profile explicitly. Validation and Export check the revision against this profile;
/// the changed profile is versioned in the session and saved with the project, and Cancel leaves it unchanged.
/// Each allowed set lists one name per line; a name with whitespace is refused before the profile changes.
/// </summary>
public sealed class ValidationProfileDialog : DialogView
{
    private readonly ValidationProfile _current;
    private readonly CheckBox _blockExport, _inlineStyles, _generatedStyles;
    private readonly ( string Label, TextBox Field, IReadOnlySet<string> Current )[] _sets;
    private readonly TextBlock _error;
    private readonly Button _apply;

    public ValidationProfileDialog( ValidationProfile current )
    {
        _current = current;
        Classes.Add( StudioClasses.ValidationProfileDialog );
        Title = FindingsText.ValidationProfile;
        _blockExport = Forms.Register( "ProfileBlockExport",
            new CheckBox
            {
                Content = FindingsText.BlockExportOnValidationErrors,
                IsChecked = current.BlockExportOnErrors
            } );
        _inlineStyles = Forms.Register( "ProfileInlineStyles",
            new CheckBox
            {
                Content = FindingsText.AllowInlineStyleAttributes,
                IsChecked = current.AllowInlineStyles
            } );
        _generatedStyles = Forms.Register( "ProfileGeneratedStyles", new CheckBox
        {
            Content = FindingsText.AllowVerifiedGeneratedStyles,
            IsChecked = current.AllowGeneratedStyleClasses
        } );
        ToolTip.SetTip( _generatedStyles, FindingsText.VerifiedGeneratedStylesHelp );
        _sets =
        [
            NameList( "ProfileElements", FindingsText.AllowedElements, current.AllowedElements ),
            NameList( "ProfileAttributes", FindingsText.AllowedAttributes, current.AllowedAttributes ),
            NameList( "ProfileClasses", FindingsText.AllowedClasses, current.AllowedClasses ),
            NameList( "ProfileCssProperties", FindingsText.AllowedCssProperties, current.AllowedCssProperties ),
            NameList( "ProfileMetadata", FindingsText.AllowedMetadata, current.AllowedMetadata ),
            NameList( "ProfileMetadataProperties", FindingsText.AllowedMetadataProperties, current.AllowedMetadataProperties )
        ];
        var lists = Forms.Register( "ProfileLists",
            new TabControl
            {
                ItemsSource = _sets.Select( set => new TabItem
                {
                    Header = set.Label,
                    Content = set.Field
                } ).ToArray()
            } );
        _error = Forms.Register( "ProfileError",
            new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsVisible = false,
                Classes = { StudioClasses.FileError }
            } );
        _apply = new Button
        {
            Content = FindingsText.ApplyValidationProfile,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        _apply.Click += ( _, _ ) =>
        {
            if ( Candidate() is { } profile )
            {
                Close( profile );
            }
        };
        foreach ( var ( _, field, _ ) in _sets )
        {
            field.TextChanged += ( _, _ ) => Candidate();
        }

        // The refusal stays in view above the lists while they scroll.
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( FindingsText.ValidationProfileExplanation ), _blockExport, _inlineStyles, _generatedStyles, _error ],
            _apply,
            lists );
    }

    /// <summary>
    /// The profile the dialog describes, or null with the refusal shown when a name has whitespace. Unchanged sets
    /// keep the current instances, so an unchanged dialog yields an equal profile.
    /// </summary>
    public ValidationProfile? Candidate()
    {
        var sets = new IReadOnlySet<string>[ _sets.Length ];
        for ( var index = 0; index < _sets.Length; index ++ )
        {
            var ( label, field, current ) = _sets[ index ];
            var names = ( field.Text ?? "" ).Split( '\n' ).Select( line => line.Trim() ).Where( line => line.Length > 0 ).ToArray();
            if ( names.FirstOrDefault( name => name.Any( char.IsWhiteSpace ) ) is { } invalid )
            {
                _error.Text = ControlsText.Format( FindingsText.ProfileNameCannotContainWhitespace, invalid, label );
                _error.IsVisible = true;
                _apply.IsEnabled = false;
                return null;
            }

            sets[ index ] = current.SetEquals( names ) ? current : ValidationProfile.Set( names );
        }

        _error.IsVisible = false;
        _apply.IsEnabled = true;
        return _current with
        {
            BlockExportOnErrors = _blockExport.IsChecked == true,
            AllowInlineStyles = _inlineStyles.IsChecked == true,
            AllowGeneratedStyleClasses = _generatedStyles.IsChecked == true,
            AllowedElements = sets[ 0 ],
            AllowedAttributes = sets[ 1 ],
            AllowedClasses = sets[ 2 ],
            AllowedCssProperties = sets[ 3 ],
            AllowedMetadata = sets[ 4 ],
            AllowedMetadataProperties = sets[ 5 ]
        };
    }

    private ( string Label, TextBox Field, IReadOnlySet<string> Current ) NameList( string name, string label, IReadOnlySet<string> names ) => ( label, Forms.Register( name,
        new TextBox
        {
            Text = string.Join( "\n", names.Order( StringComparer.Ordinal ) ),
            AcceptsReturn = true
        },
        label ), names );
}
