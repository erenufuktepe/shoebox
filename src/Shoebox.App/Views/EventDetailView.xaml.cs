using System.Windows.Controls;
using Shoebox.App.ViewModels;

namespace Shoebox.App.Views;

public partial class EventDetailView : UserControl
{
    public EventDetailView()
    {
        InitializeComponent();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is PreviewViewModel preview)
            preview.SelectedItems = Items.SelectedItems.Cast<ItemViewModel>().ToList();
    }
}
