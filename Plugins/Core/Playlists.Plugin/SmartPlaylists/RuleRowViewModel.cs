// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Aurena.Core.SmartPlaylists;
using Aurena.UI.Extensions;
using ReactiveUI;

namespace Playlists.Plugin.SmartPlaylists;

// One row in the Rules section: a property, an operator, and a type-matched value editor. The available
// operators and which value editor shows are driven entirely by the chosen property's descriptor, so the
// row can only express valid combinations — the user picks from dropdowns rather than typing free-form
// queries.
internal sealed class RuleRowViewModel : ReactiveObject
{
    private readonly ITrackPropertyCatalog _catalog;
    private FilterOption _selectedFilter = null!;
    private PropertyDescriptor _selectedProperty;

    public RuleRowViewModel(
        ITrackPropertyCatalog catalog, IReadOnlyList<string> genres, Action<RuleRowViewModel> remove)
    {
        _catalog = catalog;
        Genres = genres;
        Properties = catalog.Properties;
        _selectedProperty = Properties[0];
        RemoveCommand = ReactiveCommand.Create(() => remove(this));

        ApplyProperty(_selectedProperty);
    }

    public IReadOnlyList<PropertyDescriptor> Properties { get; }

    public IReadOnlyList<string> Genres { get; }

    public IReadOnlyList<DateUnit> Units { get; } = Enum.GetValues<DateUnit>();

    public ObservableCollection<FilterOption> Filters { get; } = [];

    public ICommand RemoveCommand { get; }

    // False for the sole remaining rule — a smart playlist must keep at least one. Set by the editor
    // as rules are added and removed.
    public bool CanRemove
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public PropertyDescriptor SelectedProperty
    {
        get => _selectedProperty;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedProperty))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedProperty, value);
            ApplyProperty(value);
        }
    }

    public FilterOption SelectedFilter
    {
        get => _selectedFilter;
        set => this.RaiseAndSetIfChanged(ref _selectedFilter, value);
    }

    // Editor visibility flags — exactly one is true for a given property.
    public bool IsText => SelectedProperty.Editor == ValueEditorKind.Text;
    public bool IsGenre => SelectedProperty.Editor == ValueEditorKind.Genre;
    public bool IsRating => SelectedProperty.Editor == ValueEditorKind.Rating;
    public bool IsDuration => SelectedProperty.Editor == ValueEditorKind.Duration;
    public bool IsNumber => SelectedProperty.Editor == ValueEditorKind.Number;
    public bool IsRelativeDate => SelectedProperty.Editor == ValueEditorKind.RelativeDate;

    public string TextInput
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string? SelectedGenre
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int RatingValue
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 4;

    public double DurationMinutes
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 3;

    public double NumberInput
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int RelativeAmount
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 30;

    public DateUnit SelectedUnit
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = DateUnit.Days;

    public Rule ToRule()
    {
        var value = SelectedProperty.Editor switch
        {
            ValueEditorKind.Text => (QueryValue)new TextValue(TextInput),
            ValueEditorKind.Genre => new TextValue(SelectedGenre ?? string.Empty),
            ValueEditorKind.Rating => new NumberValue(RatingValue),
            ValueEditorKind.Duration => new NumberValue(DurationMinutes * 60),
            ValueEditorKind.Number => new NumberValue(NumberInput),
            ValueEditorKind.RelativeDate => new RelativeDateValue(RelativeAmount, SelectedUnit),
            _ => new TextValue(string.Empty)
        };

        return new Rule(SelectedProperty.Property, SelectedFilter.Value, value);
    }

    public void LoadFrom(Rule rule)
    {
        SelectedProperty = _catalog.Get(rule.Property);
        SelectedFilter = Filters.FirstOrDefault(f => f.Value == rule.Operator) ?? Filters[0];

        switch (rule.Value)
        {
            case TextValue text when SelectedProperty.Editor == ValueEditorKind.Genre:
                SelectedGenre = text.Text;
                break;
            case TextValue text:
                TextInput = text.Text;
                break;
            case NumberValue number when SelectedProperty.Editor == ValueEditorKind.Rating:
                RatingValue = (int)number.Number;
                break;
            case NumberValue number when SelectedProperty.Editor == ValueEditorKind.Duration:
                DurationMinutes = number.Number / 60;
                break;
            case NumberValue number:
                NumberInput = number.Number;
                break;
            case RelativeDateValue relative:
                RelativeAmount = relative.Amount;
                SelectedUnit = relative.Unit;
                break;
        }
    }

    private void ApplyProperty(PropertyDescriptor descriptor)
    {
        Filters.ReplaceWith(descriptor.ValidFilters.Select(op =>
            new FilterOption(op, FilterOptionLabels.Describe(op))));

        SelectedFilter = Filters[0];

        this.RaisePropertyChanged(nameof(IsText));
        this.RaisePropertyChanged(nameof(IsGenre));
        this.RaisePropertyChanged(nameof(IsRating));
        this.RaisePropertyChanged(nameof(IsDuration));
        this.RaisePropertyChanged(nameof(IsNumber));
        this.RaisePropertyChanged(nameof(IsRelativeDate));
    }
}