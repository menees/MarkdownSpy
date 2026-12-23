namespace MarkdownSpy;

using Menees.Windows.Forms;

internal static class Program
{
	internal const string AppTitle = "Markdown Spy";

	[STAThread]
	private static void Main(string[] args)
	{
		ApplicationConfiguration.Initialize();
		WindowsUtility.InitializeApplication(AppTitle, null);
		Application.SetColorMode(SystemColorMode.System);
		Application.Run(new MainForm(args.FirstOrDefault()));
	}
}
