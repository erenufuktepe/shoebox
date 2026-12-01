using System.Windows;
using Microsoft.Win32;
using Shoebox.App.Views;

namespace Shoebox.App.Services;

public sealed class WpfDialogs : IDialogs
{
    private static Window? Owner => Application.Current.MainWindow;

    public string? PickFolder(string title, string? initial)
    {
        var dialog = new OpenFolderDialog { Title = title, InitialDirectory = initial ?? "" };
        return dialog.ShowDialog(Owner) == true ? dialog.FolderName : null;
    }

    public bool Confirm(string title, string text) =>
        MessageBox.Show(Owner!, text, title, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    public string? Prompt(string title, string label, string? initial)
    {
        var window = new PromptWindow(title, label, initial) { Owner = Owner };
        return window.ShowDialog() == true ? window.Answer : null;
    }

    public void ShowReport(string title, string text, string? reportPath) =>
        new ReportWindow(title, text, reportPath) { Owner = Owner }.ShowDialog();

    public void ShowAbout() => new AboutWindow { Owner = Owner }.ShowDialog();
}
