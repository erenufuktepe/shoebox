using System.Windows;

namespace Shoebox.App.Views;

public partial class PromptWindow : Window
{
    public PromptWindow(string title, string label, string? initial)
    {
        InitializeComponent();
        Title = title;
        LabelText.Text = label;
        AnswerBox.Text = initial ?? "";
        AnswerBox.SelectAll();
    }

    public string Answer => AnswerBox.Text;

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
