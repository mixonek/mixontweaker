using System.Windows;
using System.Windows.Controls;

namespace MixonTweaks.Views;

/// <summary>Filter toolbar and virtualized, grouped list of tweak cards.</summary>
public partial class TweakListView : UserControl
{
    public static readonly DependencyProperty ShowCategoryProperty =
        DependencyProperty.Register(nameof(ShowCategory), typeof(bool), typeof(TweakListView), new PropertyMetadata(false));

    public TweakListView()
    {
        InitializeComponent();
    }

    /// <summary>Shows the category name on each card (used by the search results).</summary>
    public bool ShowCategory
    {
        get => (bool)GetValue(ShowCategoryProperty);
        set => SetValue(ShowCategoryProperty, value);
    }
}
