namespace Shoebox.App.Services;

public interface IDialogs
{
    string? PickFolder(string title, string? initial);

    bool Confirm(string title, string text);

    string? Prompt(string title, string label, string? initial);

    void ShowReport(string title, string text, string? reportPath);

    void ShowAbout();
}
