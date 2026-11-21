namespace BookProof.App.Dialogs.Validation;

/// <summary>
/// Edits the active validation profile explicitly. Validation and Export check the revision against this profile;
/// the changed profile is versioned in the session and saved with the project, and Cancel leaves it unchanged.
/// Each allowed set lists one name per line; a name with whitespace is refused before the profile changes.
/// </summary>
internal sealed class ValidationProfileDialog : StudioDialog
{
    private readonly ValidationProfile _current;
    private readonly CheckBox _blockExport, _inlineStyles, _generatedStyles;
    private readonly ( string Label, TextBox Field, IReadOnlySet<string> Current )[] _sets;
    private readonly TextBlock _error;
    private readonly Button _apply;

    internal ValidationProfileDialog( ValidationProfile current )
    {
        _current = current;
        Classes.Add( "studio-validation-profile-dialog" );
        Title = UiText.ValidationProfile;
        _blockExport = Register( "ProfileBlockExport",
            new CheckBox
            {
                Content = UiText.BlockExportOnValidationErrors,
                IsChecked = current.BlockExportOnErrors
            } );
        _inlineStyles = Register( "ProfileInlineStyles",
            new CheckBox
            {
                Content = UiText.AllowInlineStyleAttributes,
                IsChecked = current.AllowInlineStyles
            } );
        _generatedStyles = Register( "ProfileGeneratedStyles", new CheckBox
        {
            Content = UiText.AllowVerifiedGeneratedStyles,
            IsChecked = current.AllowGeneratedStyleClasses
        } );
        ToolTip.SetTip( _generatedStyles, UiText.VerifiedGeneratedStylesHelp );
        _sets =
        [
            NameList( "ProfileElements", UiText.AllowedElements, current.AllowedElements ),
            NameList( "ProfileAttributes", UiText.AllowedAttributes, current.AllowedAttributes ),
            NameList( "ProfileClasses", UiText.AllowedClasses, current.AllowedClasses ),
            NameList( "ProfileCssProperties", UiText.AllowedCssProperties, current.AllowedCssProperties ),
            NameList( "ProfileMetadata", UiText.AllowedMetadata, current.AllowedMetadata ),
            NameList( "ProfileMetadataProperties", UiText.AllowedMetadataProperties, current.AllowedMetadataProperties )
        ];
        var lists = Register( "ProfileLists",
            new TabControl
            {
                ItemsSource = _sets.Select( set => new TabItem
                {
                    Header = set.Label,
                    Content = set.Field
                } ).ToArray()
            } );
        _error = Register( "ProfileError",
            new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsVisible = false,
                Classes = { "studio-file-error" }
            } );
        _apply = new Button
        {
            Content = UiText.ApplyValidationProfile,
            IsDefault = true,
            Classes = { "studio-primary" }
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

        Content = new DockPanel
        {
            Classes = { "studio-dialog-panel" },
            Children =
            {
                Docked( new StackPanel
                {
                    Classes = { "studio-dialog-panel" },
                    Children =
                    {
                        DialogTitle( Title ),
                        WrappedText( UiText.ValidationProfileExplanation ),
                        _blockExport,
                        _inlineStyles,
                        _generatedStyles
                    }
                }, Avalonia.Controls.Dock.Top ),
                Docked( StudioControls.Row( CancelButton(), _apply ), Avalonia.Controls.Dock.Bottom ),
                Docked( _error, Avalonia.Controls.Dock.Bottom ),
                lists
            }
        };
    }

    /// <summary>
    /// The profile the dialog describes, or null with the refusal shown when a name has whitespace. Unchanged sets
    /// keep the current instances, so an unchanged dialog yields an equal profile.
    /// </summary>
    internal ValidationProfile? Candidate()
    {
        var sets = new IReadOnlySet<string>[ _sets.Length ];
        for ( var index = 0; index < _sets.Length; index ++ )
        {
            var ( label, field, current ) = _sets[ index ];
            var names = ( field.Text ?? "" ).Split( '\n' ).Select( line => line.Trim() ).Where( line => line.Length > 0 ).ToArray();
            if ( names.FirstOrDefault( name => name.Any( char.IsWhiteSpace ) ) is { } invalid )
            {
                _error.Text = UiText.Format( UiText.ProfileNameCannotContainWhitespace, invalid, label );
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

    private ( string Label, TextBox Field, IReadOnlySet<string> Current ) NameList( string name, string label, IReadOnlySet<string> names ) => ( label, Register( name,
        new TextBox
        {
            Text = string.Join( "\n", names.Order( StringComparer.Ordinal ) ),
            AcceptsReturn = true,
            Classes = { "studio-validation-profile-list" }
        },
        label ), names );
}
