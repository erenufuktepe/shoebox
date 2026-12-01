using System.Reflection;
using System.Windows;

namespace Shoebox.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var version = typeof(AboutWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        VersionText.Text = $"Version {version?.Split('+')[0] ?? "unknown"}";
    }
}
