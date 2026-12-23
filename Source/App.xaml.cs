using System.Windows;

namespace IRLMMO.GameEditor;

public partial class App : Application
{
    public App() => EditorInputHelp.Install();
}
