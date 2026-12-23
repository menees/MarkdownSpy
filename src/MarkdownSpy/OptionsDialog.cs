namespace MarkdownSpy;

using System.IO;

internal sealed partial class OptionsDialog : Form
{
	public OptionsDialog() => this.InitializeComponent();

	internal OptionsDialog(ViewerOptions options)
		: this()
	{
		this.Options = options;
		this.reloadPrevious.Checked = options.ReloadPrevious;
		this.rememberContents.Checked = options.RememberContents;
		this.preferredEditor.Text = options.PreferredEditor;
		this.useNotepadPlusPlus.Checked = options.UseNotepadPlusPlus;
		this.useVsCode.Checked = options.UseVsCode;
	}

	internal ViewerOptions Options { get; private set; } = ViewerOptions.Default;

	private void OnBrowseForEditor(object? sender, EventArgs e)
	{
		using OpenFileDialog dialog = new()
		{
			Title = "Select Preferred Editor",
			Filter = "Applications (*.exe)|*.exe",
			RestoreDirectory = true,
			AddToRecent = false,
			FileName = this.preferredEditor.Text,
		};
		if (dialog.ShowDialog(this) == DialogResult.OK)
		{
			this.preferredEditor.Text = dialog.FileName;
		}
	}

	private void AcceptOptions(object? sender, EventArgs e)
	{
		string editor = Environment.ExpandEnvironmentVariables(this.preferredEditor.Text.Trim().Trim('"'));
		if (editor.Length > 0 && (!Path.IsPathFullyQualified(editor) || !Path.GetExtension(editor).Equals(".exe", StringComparison.OrdinalIgnoreCase)
			|| editor.IndexOfAny(Path.GetInvalidPathChars()) >= 0))
		{
			MessageBox.Show(this, "Enter the full path to an .exe file.", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
			this.preferredEditor.Focus();
		}
		else
		{
			this.Options = new ViewerOptions(this.reloadPrevious.Checked, this.rememberContents.Checked, editor,
				this.useNotepadPlusPlus.Checked, this.useVsCode.Checked);
			this.DialogResult = DialogResult.OK;
		}
	}
}
