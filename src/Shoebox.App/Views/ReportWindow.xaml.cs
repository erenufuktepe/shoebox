using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Shoebox.App.Services;

namespace Shoebox.App.Views;

public partial class ReportWindow : Window
{
    private readonly string? _reportPath;

    public ReportWindow(string title, string text, string? reportPath)
    {
        InitializeComponent();
        Title = title;
        Body.Text = text;
        _reportPath = reportPath;
        OpenButton.Visibility = reportPath is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_reportPath!) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            AppLog.Error(ex);
            MessageBox.Show(this, ex.Message, "Could not open the report", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
