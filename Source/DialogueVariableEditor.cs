using System.Text.RegularExpressions;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private StackPanel DialogueField(string label, string property, bool multiline = false)
    {
        var field = Field(label, property, multiline);
        var entry = field.Children.OfType<TextBox>().Single();
        var variables = new[] { ("[name]", "character name"), ("[class]", "active class"), ("[level]", "active class level") };
        var buttons = new WrapPanel();
        foreach (var (token, meaning) in variables)
        {
            var button = Button(token, () =>
            {
                var caret = entry.SelectionStart;
                entry.SelectedText = token;
                entry.CaretIndex = caret + token.Length;
                entry.Focus();
            });
            button.ToolTip = $"Inserts the {meaning} at the cursor. Android fills it in when the dialogue is shown.";
            buttons.Children.Add(button);
        }
        field.Children.Add(buttons);
        return field;
    }
}

internal static partial class DialogueVariablePreview
{
    internal const string Example = "Preview variables use Rowan, Hunter, and level 12.";

    [GeneratedRegex(@"\[(name|class|level)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    internal static string Render(string text) => Token().Replace(text, match => match.Groups[1].Value.ToLowerInvariant() switch
    {
        "name" => "Rowan",
        "class" => "Hunter",
        "level" => "12",
        _ => match.Value
    });
}
